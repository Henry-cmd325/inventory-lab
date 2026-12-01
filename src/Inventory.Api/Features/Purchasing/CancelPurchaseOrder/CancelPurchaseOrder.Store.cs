using Inventory.Api.Infrastructure;
using Inventory.Domain.Purchasing;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Purchasing.CancelPurchaseOrder;

public interface ICancelPurchaseOrderStore
{
    Task<CancelPurchaseOrderStore.Loaded?> FindAsync(PurchaseOrderId id, CancellationToken ct);

    Task SaveAsync(CancelPurchaseOrderStore.Loaded loaded, CancellationToken ct);
}

public sealed class CancelPurchaseOrderStore(NpgsqlDataSource db) : ICancelPurchaseOrderStore
{
    /// <summary>The order plus the row version read from the database.</summary>
    public sealed record Loaded(PurchaseOrder Order, int Version);

    public async Task<Loaded?> FindAsync(PurchaseOrderId id, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            SELECT o.supplier, o.status, o.version, l.sku, l.ordered, l.received
            FROM purchase_orders o JOIN purchase_order_lines l ON l.order_id = o.id
            WHERE o.id = $1 ORDER BY l.line_no
            """);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        string? supplier = null, status = null;
        var version = 0;
        var lines = new List<(Sku, int, int)>();
        while (await reader.ReadAsync(ct))
        {
            supplier = reader.GetString(0);
            status = reader.GetString(1);
            version = reader.GetInt32(2);
            lines.Add((Sku.Parse(reader.GetString(3)), reader.GetInt32(4), reader.GetInt32(5)));
        }

        return supplier is null
            ? null
            : new Loaded(PurchaseOrder.Restore(id, Supplier.Parse(supplier), PurchaseOrderStatusText.Parse(status) ?? (PurchaseOrderStatus)(-1), lines), version);
    }

    public async Task SaveAsync(Loaded loaded, CancellationToken ct)
    {
        await using var command = db.CreateCommand("UPDATE purchase_orders SET status = $2, version = version + 1 WHERE id = $1 AND version = $3");
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = loaded.Order.Id.Value });
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = PurchaseOrderStatusText.Of(loaded.Order.Status) });
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Version });
        if (await command.ExecuteNonQueryAsync(ct) != 1)
        {
            throw new ConcurrencyConflictException($"Purchase order {loaded.Order.Id} changed while cancelling. Try again.");
        }
    }
}
