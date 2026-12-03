using Inventory.Api.Infrastructure;
using Npgsql;

namespace Inventory.Api.Features.Selling.ListSalesOrders;

public interface IListSalesOrdersStore
{
    Task<(IReadOnlyList<SalesOrderSummary> Items, long Total)> ListAsync(string? customer, string? status, PageRequest page, CancellationToken ct);
}

/// <summary>A report query: reads straight into the summary, no aggregate is restored.</summary>
public sealed class ListSalesOrdersStore(NpgsqlDataSource db) : IListSalesOrdersStore
{
    private const string Filter = "($1::text IS NULL OR o.customer = $1) AND ($2::text IS NULL OR o.status = $2)";

    public async Task<(IReadOnlyList<SalesOrderSummary> Items, long Total)> ListAsync(string? customer, string? status, PageRequest page, CancellationToken ct)
    {
        await using var command = db.CreateCommand($"""
            SELECT o.id, o.customer, o.status,
                   (SELECT count(*)::int FROM sales_order_lines l WHERE l.order_id = o.id),
                   (SELECT sum(l.quantity)::int FROM sales_order_lines l WHERE l.order_id = o.id),
                   count(*) OVER ()
            FROM sales_orders o
            WHERE {Filter}
            ORDER BY o.created_at, o.id
            LIMIT $3 OFFSET $4
            """);
        AddFilter(command, customer, status);
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = page.Size });
        command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = page.Offset });
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<SalesOrderSummary>();
        long total = 0;
        while (await reader.ReadAsync(ct))
        {
            items.Add(new SalesOrderSummary(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetInt32(3), reader.GetInt32(4)));
            total = reader.GetInt64(5);
        }

        if (items.Count == 0 && page.Offset > 0)
        {
            await using var count = db.CreateCommand($"SELECT count(*) FROM sales_orders o WHERE {Filter}");
            AddFilter(count, customer, status);
            total = (long)(await count.ExecuteScalarAsync(ct))!;
        }

        return (items, total);
    }

    private static void AddFilter(NpgsqlCommand command, string? customer, string? status)
    {
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = customer });
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = status });
    }
}
