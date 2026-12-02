using Inventory.Api.Infrastructure;
using Inventory.Domain.Adjusting;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Adjusting.ReverseStockAdjustment;

public interface IReverseStockAdjustmentStore
{
    Task<ReverseStockAdjustmentStore.Loaded?> FindAsync(StockAdjustmentId id, CancellationToken ct);

    Task SaveAsync(ReverseStockAdjustmentStore.Loaded loaded, CancellationToken ct);
}

public sealed class ReverseStockAdjustmentStore(NpgsqlDataSource db) : IReverseStockAdjustmentStore
{
    /// <summary>The adjustment and the stock item of its SKU, each with its row version.</summary>
    public sealed record Loaded(StockAdjustment Adjustment, int AdjustmentVersion, StockItem Stock, int StockVersion);

    public async Task<Loaded?> FindAsync(StockAdjustmentId id, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            SELECT a.sku, a.reason, a.quantity, a.note, a.status, a.version, s.on_hand, s.reserved, s.being_counted, s.version
            FROM stock_adjustments a JOIN stock_items s ON s.sku = a.sku
            WHERE a.id = $1
            """);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        var sku = Sku.Parse(reader.GetString(0));
        var adjustment = StockAdjustment.Restore(id, sku, AdjustmentReasons.Parse(reader.GetString(1)), reader.GetInt32(2),
            reader.IsDBNull(3) ? null : reader.GetString(3), StockAdjustmentStatusText.Parse(reader.GetString(4)) ?? (StockAdjustmentStatus)(-1));
        var stock = StockItem.Restore(sku, reader.GetInt32(6), reader.GetInt32(7), reader.GetBoolean(8));
        return new Loaded(adjustment, reader.GetInt32(5), stock, reader.GetInt32(9));
    }

    public async Task SaveAsync(Loaded loaded, CancellationToken ct)
    {
        var (adjustment, stock) = (loaded.Adjustment, loaded.Stock);
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        await using (var update = new NpgsqlCommand("UPDATE stock_adjustments SET status = $2, version = version + 1 WHERE id = $1 AND version = $3", connection, tx))
        {
            update.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = adjustment.Id.Value });
            update.Parameters.Add(new NpgsqlParameter<string> { TypedValue = StockAdjustmentStatusText.Of(adjustment.Status) });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.AdjustmentVersion });
            if (await update.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Stock adjustment {adjustment.Id} changed while reversing. Try again.");
            }
        }

        await using (var update = new NpgsqlCommand(
            "UPDATE stock_items SET on_hand = $2, version = version + 1 WHERE sku = $1 AND version = $3", connection, tx))
        {
            update.Parameters.Add(new NpgsqlParameter<string> { TypedValue = stock.Sku.Value });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = stock.OnHand });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.StockVersion });
            if (await update.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Stock of {stock.Sku} changed while reversing adjustment {adjustment.Id}. Try again.");
            }
        }

        await tx.CommitAsync(ct);
    }
}
