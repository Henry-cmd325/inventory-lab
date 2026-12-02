using Inventory.Api.Infrastructure;
using Inventory.Domain.Counting;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Counting.RecordStockCount;

public interface IRecordStockCountStore
{
    Task<RecordStockCountStore.Loaded?> FindAsync(StockCountId id, CancellationToken ct);

    Task SaveAsync(RecordStockCountStore.Loaded loaded, CancellationToken ct);
}

public sealed class RecordStockCountStore(NpgsqlDataSource db) : IRecordStockCountStore
{
    /// <summary>The count plus its row version.</summary>
    public sealed record Loaded(StockCount Count, int Version);

    public async Task<Loaded?> FindAsync(StockCountId id, CancellationToken ct)
    {
        await using var command = db.CreateCommand("SELECT sku, status, expected, counted, version FROM stock_counts WHERE id = $1");
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        var count = StockCount.Restore(id, Sku.Parse(reader.GetString(0)),
            StockCountStatusText.Parse(reader.GetString(1)) ?? (StockCountStatus)(-1),
            reader.GetInt32(2), reader.IsDBNull(3) ? null : reader.GetInt32(3));
        return new Loaded(count, reader.GetInt32(4));
    }

    public async Task SaveAsync(Loaded loaded, CancellationToken ct)
    {
        await using var command = db.CreateCommand("UPDATE stock_counts SET counted = $2, version = version + 1 WHERE id = $1 AND version = $3");
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = loaded.Count.Id.Value });
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Count.Counted!.Value });
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Version });
        if (await command.ExecuteNonQueryAsync(ct) != 1)
        {
            throw new ConcurrencyConflictException($"Stock count {loaded.Count.Id} changed while recording. Try again.");
        }
    }
}
