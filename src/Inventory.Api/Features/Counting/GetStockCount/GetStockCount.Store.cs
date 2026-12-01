using Inventory.Domain.Counting;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Counting.GetStockCount;

public interface IGetStockCountStore
{
    Task<StockCount?> FindAsync(StockCountId id, CancellationToken ct);
}

/// <summary>Read only: no row version, because nothing is written.</summary>
public sealed class GetStockCountStore(NpgsqlDataSource db) : IGetStockCountStore
{
    public async Task<StockCount?> FindAsync(StockCountId id, CancellationToken ct)
    {
        await using var command = db.CreateCommand("SELECT sku, status, expected, counted FROM stock_counts WHERE id = $1");
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        return StockCount.Restore(id, Sku.Parse(reader.GetString(0)), StockCountStatusText.Parse(reader.GetString(1)) ?? (StockCountStatus)(-1),
            reader.GetInt32(2), reader.IsDBNull(3) ? null : reader.GetInt32(3));
    }
}
