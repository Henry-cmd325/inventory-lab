using Inventory.Domain.Adjusting;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Adjusting.GetStockAdjustment;

public interface IGetStockAdjustmentStore
{
    Task<StockAdjustment?> FindAsync(StockAdjustmentId id, CancellationToken ct);
}

/// <summary>Read only: no row version, because nothing is written.</summary>
public sealed class GetStockAdjustmentStore(NpgsqlDataSource db) : IGetStockAdjustmentStore
{
    public async Task<StockAdjustment?> FindAsync(StockAdjustmentId id, CancellationToken ct)
    {
        await using var command = db.CreateCommand("SELECT sku, reason, quantity, note, status FROM stock_adjustments WHERE id = $1");
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        return StockAdjustment.Restore(id, Sku.Parse(reader.GetString(0)), AdjustmentReasons.Parse(reader.GetString(1)), reader.GetInt32(2),
            reader.IsDBNull(3) ? null : reader.GetString(3), StockAdjustmentStatusText.Parse(reader.GetString(4)) ?? (StockAdjustmentStatus)(-1));
    }
}
