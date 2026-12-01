using Inventory.Api.Infrastructure;
using Inventory.Domain.Counting;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Counting.ListStockCounts;

public interface IListStockCountsStore
{
    Task<(IReadOnlyList<StockCountView> Items, long Total)> ListAsync(string? status, Sku? sku, PageRequest page, CancellationToken ct);
}

/// <summary>A report query: reads straight into the view, no aggregate is restored. The variance still comes from the domain rule.</summary>
public sealed class ListStockCountsStore(NpgsqlDataSource db) : IListStockCountsStore
{
    private const string Filter = "($1::text IS NULL OR status = $1) AND ($2::text IS NULL OR sku = $2)";

    public async Task<(IReadOnlyList<StockCountView> Items, long Total)> ListAsync(string? status, Sku? sku, PageRequest page, CancellationToken ct)
    {
        await using var command = db.CreateCommand($"""
            SELECT id, sku, status, expected, counted, count(*) OVER ()
            FROM stock_counts
            WHERE {Filter}
            ORDER BY created_at, id
            LIMIT $3 OFFSET $4
            """);
        AddFilter(command, status, sku);
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = page.Size });
        command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = page.Offset });
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<StockCountView>();
        long total = 0;
        while (await reader.ReadAsync(ct))
        {
            int expected = reader.GetInt32(3);
            int? counted = reader.IsDBNull(4) ? null : reader.GetInt32(4);
            items.Add(new StockCountView(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), expected, counted, StockCount.VarianceOf(expected, counted)));
            total = reader.GetInt64(5);
        }

        if (items.Count == 0 && page.Offset > 0)
        {
            await using var countCommand = db.CreateCommand($"SELECT count(*) FROM stock_counts WHERE {Filter}");
            AddFilter(countCommand, status, sku);
            total = (long)(await countCommand.ExecuteScalarAsync(ct))!;
        }

        return (items, total);
    }

    private static void AddFilter(NpgsqlCommand command, string? status, Sku? sku)
    {
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = status });
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = sku?.Value });
    }
}
