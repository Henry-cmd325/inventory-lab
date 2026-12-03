using Inventory.Api.Infrastructure;
using Inventory.Domain.Selling;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Selling.PlaceSalesOrder;

public interface IPlaceSalesOrderStore
{
    Task<PlaceSalesOrderStore.Loaded> FindStockAsync(IReadOnlyList<Sku> skus, CancellationToken ct);

    Task InsertAsync(SalesOrder order, PlaceSalesOrderStore.Loaded loaded, CancellationToken ct);
}

public sealed class PlaceSalesOrderStore(NpgsqlDataSource db) : IPlaceSalesOrderStore
{
    /// <summary>The stock item of every SKU on the order, with its row version. A SKU never stored gets a new empty item (version 0).</summary>
    public sealed record Loaded(IReadOnlyDictionary<Sku, StockItem> Items, IReadOnlyDictionary<Sku, int> Versions);

    public async Task<Loaded> FindStockAsync(IReadOnlyList<Sku> skus, CancellationToken ct)
    {
        var items = skus.ToDictionary(s => s, StockItem.Create);
        var versions = skus.ToDictionary(s => s, _ => 0);
        if (skus.Count == 0)
        {
            return new Loaded(items, versions);   // the order rejects "no lines" itself (400)
        }

        // One parameter per SKU, not "= ANY($1)": NpgsqlSlimDataSourceBuilder leaves array types off unless EnableArrays() is called.
        var placeholders = string.Join(", ", skus.Select((_, i) => $"${i + 1}"));
        await using var command = db.CreateCommand($"SELECT sku, on_hand, reserved, version, being_counted FROM stock_items WHERE sku IN ({placeholders})");
        foreach (var sku in skus)
        {
            command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
        }

        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
        {
            var sku = Sku.Parse(reader.GetString(0));
            items[sku] = StockItem.Restore(sku, reader.GetInt32(1), reader.GetInt32(2), reader.GetBoolean(4));
            versions[sku] = reader.GetInt32(3);
        }

        return new Loaded(items, versions);
    }

    public async Task InsertAsync(SalesOrder order, Loaded loaded, CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        // Stock rows first, always in SKU order: two orders that share SKUs then lock them in the same order and never deadlock.
        foreach (var line in order.Lines.OrderBy(l => l.Sku.Value, StringComparer.Ordinal))
        {
            var item = loaded.Items[line.Sku];
            await using var update = new NpgsqlCommand("UPDATE stock_items SET reserved = $2, version = version + 1 WHERE sku = $1 AND version = $3", connection, tx);
            update.Parameters.Add(new NpgsqlParameter<string> { TypedValue = line.Sku.Value });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = item.Reserved });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Versions[line.Sku] });
            if (await update.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Stock of {line.Sku} changed while placing sales order {order.Id}. Try again.");
            }
        }

        await using (var insert = new NpgsqlCommand("INSERT INTO sales_orders (id, customer, status, version) VALUES ($1, $2, $3, 1)", connection, tx))
        {
            insert.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = order.Id.Value });
            insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = order.Customer.Name });
            insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = SalesOrderStatusText.Of(order.Status) });
            await insert.ExecuteNonQueryAsync(ct);
        }

        var batch = new NpgsqlBatch(connection, tx);
        await using (batch)
        {
            for (var i = 0; i < order.Lines.Count; i++)
            {
                var command = new NpgsqlBatchCommand("INSERT INTO sales_order_lines (order_id, line_no, sku, quantity) VALUES ($1, $2, $3, $4)");
                command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = order.Id.Value });
                command.Parameters.Add(new NpgsqlParameter<short> { TypedValue = (short)(i + 1) });
                command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = order.Lines[i].Sku.Value });
                command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = order.Lines[i].Quantity.Value });
                batch.BatchCommands.Add(command);
            }

            await batch.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }
}
