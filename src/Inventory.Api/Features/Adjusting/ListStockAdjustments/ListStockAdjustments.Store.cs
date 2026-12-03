using Inventory.Api.Infrastructure;
using Inventory.Domain.Adjusting;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Adjusting.ListStockAdjustments;

public interface IListStockAdjustmentsStore
{
    Task<(IReadOnlyList<StockAdjustmentView> Items, long Total)> ListAsync(
        Sku? sku, AdjustmentReason? reason, string? status, PageRequest page, CancellationToken ct);
}

/// <summary>A report query: reads straight into the view, no aggregate is restored. The signed change still comes from the domain rule.</summary>
public sealed class ListStockAdjustmentsStore(NpgsqlDataSource db) : IListStockAdjustmentsStore
{
    private const string Filter = "($1::text IS NULL OR sku = $1) AND ($2::text IS NULL OR reason = $2) AND ($3::text IS NULL OR status = $3)";

    public async Task<(IReadOnlyList<StockAdjustmentView> Items, long Total)> ListAsync(
        Sku? sku, AdjustmentReason? reason, string? status, PageRequest page, CancellationToken ct)
    {
        await using var command = db.CreateCommand($"""
            SELECT id, sku, reason, quantity, note, status, count(*) OVER ()
            FROM stock_adjustments
            WHERE {Filter}
            ORDER BY created_at, id
            LIMIT $4 OFFSET $5
            """);
        AddFilter(command, sku, reason, status);
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = page.Size });
        command.Parameters.Add(new NpgsqlParameter<long> { TypedValue = page.Offset });
        await using var reader = await command.ExecuteReaderAsync(ct);
        var items = new List<StockAdjustmentView>();
        long total = 0;
        while (await reader.ReadAsync(ct))
        {
            var reasonText = reader.GetString(2);
            var quantity = reader.GetInt32(3);
            items.Add(new StockAdjustmentView(reader.GetGuid(0), reader.GetString(1), reasonText, quantity,
                StockAdjustment.ChangeOf(AdjustmentReasons.Parse(reasonText), quantity), reader.IsDBNull(4) ? null : reader.GetString(4), reader.GetString(5)));
            total = reader.GetInt64(6);
        }

        if (items.Count == 0 && page.Offset > 0)
        {
            await using var countCommand = db.CreateCommand($"SELECT count(*) FROM stock_adjustments WHERE {Filter}");
            AddFilter(countCommand, sku, reason, status);
            total = (long)(await countCommand.ExecuteScalarAsync(ct))!;
        }

        return (items, total);
    }

    private static void AddFilter(NpgsqlCommand command, Sku? sku, AdjustmentReason? reason, string? status)
    {
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = sku?.Value });
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = reason is { } r ? AdjustmentReasons.Text(r) : null });
        command.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = status });
    }
}
