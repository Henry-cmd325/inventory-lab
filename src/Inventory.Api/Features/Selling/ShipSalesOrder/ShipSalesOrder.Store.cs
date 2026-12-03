using Inventory.Api.Infrastructure;
using Inventory.Domain.Selling;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Selling.ShipSalesOrder;

public interface IShipSalesOrderStore
{
    Task<ShipSalesOrderStore.Loaded?> FindAsync(SalesOrderId id, CancellationToken ct);

    Task SaveAsync(ShipSalesOrderStore.Loaded loaded, CancellationToken ct);
}

public sealed class ShipSalesOrderStore(NpgsqlDataSource db) : IShipSalesOrderStore
{
    /// <summary>The order and the stock item of each of its SKUs, each with its row version.</summary>
    public sealed record Loaded(SalesOrder Order, int OrderVersion, IReadOnlyDictionary<Sku, StockItem> Stock, IReadOnlyDictionary<Sku, int> StockVersions);

    public async Task<Loaded?> FindAsync(SalesOrderId id, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            SELECT o.customer, o.status, o.version, l.sku, l.quantity, s.on_hand, s.reserved, s.version, s.being_counted
            FROM sales_orders o
            JOIN sales_order_lines l ON l.order_id = o.id
            JOIN stock_items s ON s.sku = l.sku
            WHERE o.id = $1 ORDER BY l.line_no
            """);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        string? customer = null, status = null;
        var orderVersion = 0;
        var lines = new List<(Sku, int)>();
        var stock = new Dictionary<Sku, StockItem>();
        var versions = new Dictionary<Sku, int>();
        while (await reader.ReadAsync(ct))
        {
            customer = reader.GetString(0);
            status = reader.GetString(1);
            orderVersion = reader.GetInt32(2);
            var sku = Sku.Parse(reader.GetString(3));
            lines.Add((sku, reader.GetInt32(4)));
            stock[sku] = StockItem.Restore(sku, reader.GetInt32(5), reader.GetInt32(6), reader.GetBoolean(8));
            versions[sku] = reader.GetInt32(7);
        }

        if (customer is null)
        {
            return null;
        }

        var order = SalesOrder.Restore(id, Customer.Parse(customer), SalesOrderStatusText.Parse(status) ?? (SalesOrderStatus)(-1), lines);
        return new Loaded(order, orderVersion, stock, versions);
    }

    public async Task SaveAsync(Loaded loaded, CancellationToken ct)
    {
        var order = loaded.Order;
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        await using (var update = new NpgsqlCommand("UPDATE sales_orders SET status = $2, version = version + 1 WHERE id = $1 AND version = $3", connection, tx))
        {
            update.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = order.Id.Value });
            update.Parameters.Add(new NpgsqlParameter<string> { TypedValue = SalesOrderStatusText.Of(order.Status) });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.OrderVersion });
            if (await update.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Sales order {order.Id} changed while shipping. Try again.");
            }
        }

        // Stock rows always in SKU order: transactions that share SKUs lock them in the same order and never deadlock.
        foreach (var (sku, item) in loaded.Stock.OrderBy(s => s.Key.Value, StringComparer.Ordinal))
        {
            await using var stock = new NpgsqlCommand("UPDATE stock_items SET on_hand = $2, reserved = $3, version = version + 1 WHERE sku = $1 AND version = $4", connection, tx);
            stock.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
            stock.Parameters.Add(new NpgsqlParameter<int> { TypedValue = item.OnHand });
            stock.Parameters.Add(new NpgsqlParameter<int> { TypedValue = item.Reserved });
            stock.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.StockVersions[sku] });
            if (await stock.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Stock of {sku} changed while shipping sales order {order.Id}. Try again.");
            }
        }

        await tx.CommitAsync(ct);
    }
}
