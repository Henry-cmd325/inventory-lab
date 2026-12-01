using Inventory.Api.Infrastructure;
using Npgsql;

namespace Inventory.Api.Features.Purchasing.ListPurchaseOrders;

public interface IListPurchaseOrdersStore
{
    Task<(IReadOnlyList<PurchaseOrderSummary> Items, long Total)> ListAsync(string? status, PageRequest page, CancellationToken ct);
}

/// <summary>A report query: reads straight into the summary, no aggregate is restored.</summary>
public sealed class ListPurchaseOrdersStore(NpgsqlDataSource db) : IListPurchaseOrdersStore
{
    public async Task<(IReadOnlyList<PurchaseOrderSummary> Items, long Total)> ListAsync(string? status, PageRequest page, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            SELECT o.id, o.supplier, o.status,
                   (SELECT count(*)::int FROM purchase_order_lines l WHERE l.order_id = o.id),
                   (SELECT sum(l.ordered)::int FROM purchase_order_lines l WHERE l.order_id = o.id),
                   (SELECT sum(l.received)::int FROM purchase_order_lines l WHERE l.order_id = o.id),
                   count(*) OVER ()
            FROM purchase_orders o
            WHERE $1::text IS NULL OR o.status = $1
            ORDER BY o.created_at, o.id
            LIMIT $2 OFFSET $3
            """);
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = status });
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = page.Size });
        command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = page.Offset });
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<PurchaseOrderSummary>();
        long total = 0;
        while (await reader.ReadAsync(ct))
        {
            items.Add(new PurchaseOrderSummary(
                reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetInt32(4), reader.GetInt32(5)));
            total = reader.GetInt64(6);
        }

        if (items.Count == 0 && page.Offset > 0)
        {
            total = await CountAsync(status, ct);
        }

        return (items, total);
    }

    private async Task<long> CountAsync(string? status, CancellationToken ct)
    {
        await using var command = db.CreateCommand("SELECT count(*) FROM purchase_orders WHERE $1::text IS NULL OR status = $1");
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = status });
        return (long)(await command.ExecuteScalarAsync(ct))!;
    }
}
