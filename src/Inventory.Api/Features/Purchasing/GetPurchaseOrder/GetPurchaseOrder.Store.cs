using Inventory.Domain.Purchasing;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Purchasing.GetPurchaseOrder;

public interface IGetPurchaseOrderStore
{
    Task<PurchaseOrder?> FindAsync(PurchaseOrderId id, CancellationToken ct);
}

/// <summary>Read only: no row version, because nothing is written.</summary>
public sealed class GetPurchaseOrderStore(NpgsqlDataSource db) : IGetPurchaseOrderStore
{
    public async Task<PurchaseOrder?> FindAsync(PurchaseOrderId id, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            SELECT o.supplier, o.status, l.sku, l.ordered, l.received
            FROM purchase_orders o JOIN purchase_order_lines l ON l.order_id = o.id
            WHERE o.id = $1 ORDER BY l.line_no
            """);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        string? supplier = null, status = null;
        var lines = new List<(Sku, int, int)>();
        while (await reader.ReadAsync(ct))
        {
            supplier = reader.GetString(0);
            status = reader.GetString(1);
            lines.Add((Sku.Parse(reader.GetString(2)), reader.GetInt32(3), reader.GetInt32(4)));
        }

        return supplier is null
            ? null
            : PurchaseOrder.Restore(id, Supplier.Parse(supplier), PurchaseOrderStatusText.Parse(status) ?? (PurchaseOrderStatus)(-1), lines);
    }
}
