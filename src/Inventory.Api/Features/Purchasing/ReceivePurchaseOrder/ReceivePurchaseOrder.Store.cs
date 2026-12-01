using Inventory.Api.Infrastructure;
using Inventory.Domain.Purchasing;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Purchasing.ReceivePurchaseOrder;

public interface IReceivePurchaseOrderStore
{
    Task<ReceivePurchaseOrderStore.Loaded?> FindAsync(PurchaseOrderId id, Sku sku, CancellationToken ct);

    Task SaveAsync(ReceivePurchaseOrderStore.Loaded loaded, CancellationToken ct);
}

public sealed class ReceivePurchaseOrderStore(NpgsqlDataSource db) : IReceivePurchaseOrderStore
{
    /// <summary>The order and the stock item of the received SKU, each with its row version. Stock version 0 means "not stored yet".</summary>
    public sealed record Loaded(PurchaseOrder Order, int OrderVersion, StockItem Stock, int StockVersion);

    public async Task<Loaded?> FindAsync(PurchaseOrderId id, Sku sku, CancellationToken ct)
    {
        await using var connection = await db.OpenConnectionAsync(ct);
        string? supplier = null, status = null;
        var orderVersion = 0;
        var lines = new List<(Sku, int, int)>();
        await using (var command = new NpgsqlCommand("""
            SELECT o.supplier, o.status, o.version, l.sku, l.ordered, l.received
            FROM purchase_orders o JOIN purchase_order_lines l ON l.order_id = o.id
            WHERE o.id = $1 ORDER BY l.line_no
            """, connection))
        {
            command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
            await using var reader = await command.ExecuteReaderAsync(ct);
            while (await reader.ReadAsync(ct))
            {
                supplier = reader.GetString(0);
                status = reader.GetString(1);
                orderVersion = reader.GetInt32(2);
                lines.Add((Sku.Parse(reader.GetString(3)), reader.GetInt32(4), reader.GetInt32(5)));
            }
        }

        if (supplier is null)
        {
            return null;
        }

        var order = PurchaseOrder.Restore(id, Supplier.Parse(supplier), PurchaseOrderStatusText.Parse(status) ?? (PurchaseOrderStatus)(-1), lines);

        await using var stockCommand = new NpgsqlCommand("SELECT on_hand, reserved, version, being_counted FROM stock_items WHERE sku = $1", connection);
        stockCommand.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
        await using var stockReader = await stockCommand.ExecuteReaderAsync(ct);
        return await stockReader.ReadAsync(ct)
            ? new Loaded(order, orderVersion, StockItem.Restore(sku, stockReader.GetInt32(0), stockReader.GetInt32(1), stockReader.GetBoolean(3)), stockReader.GetInt32(2))
            : new Loaded(order, orderVersion, StockItem.Create(sku), 0);
    }

    public async Task SaveAsync(Loaded loaded, CancellationToken ct)
    {
        var (order, sku) = (loaded.Order, loaded.Stock.Sku);
        var line = order.Lines.Single(l => l.Sku == sku);

        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        await using (var update = new NpgsqlCommand("UPDATE purchase_orders SET status = $2, version = version + 1 WHERE id = $1 AND version = $3", connection, tx))
        {
            update.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = order.Id.Value });
            update.Parameters.Add(new NpgsqlParameter<string> { TypedValue = PurchaseOrderStatusText.Of(order.Status) });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.OrderVersion });
            if (await update.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Purchase order {order.Id} changed while receiving. Try again.");
            }
        }

        await using (var updateLine = new NpgsqlCommand("UPDATE purchase_order_lines SET received = $3 WHERE order_id = $1 AND sku = $2", connection, tx))
        {
            updateLine.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = order.Id.Value });
            updateLine.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
            updateLine.Parameters.Add(new NpgsqlParameter<int> { TypedValue = line.Received });
            await updateLine.ExecuteNonQueryAsync(ct);
        }

        await using (var stock = loaded.StockVersion == 0
            ? new NpgsqlCommand("INSERT INTO stock_items (sku, on_hand, version) VALUES ($1, $2, 1) ON CONFLICT (sku) DO NOTHING", connection, tx)
            : new NpgsqlCommand("UPDATE stock_items SET on_hand = $2, version = version + 1 WHERE sku = $1 AND version = $3", connection, tx))
        {
            stock.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
            stock.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Stock.OnHand });
            if (loaded.StockVersion != 0)
            {
                stock.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.StockVersion });
            }

            if (await stock.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Stock of {sku} changed while receiving purchase order {order.Id}. Try again.");
            }
        }

        await tx.CommitAsync(ct);
    }
}
