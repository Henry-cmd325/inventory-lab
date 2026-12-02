using Inventory.Api.Infrastructure;
using Inventory.Domain.Adjusting;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Adjusting.RecordStockAdjustment;

public interface IRecordStockAdjustmentStore
{
    Task<RecordStockAdjustmentStore.Loaded> FindAsync(Sku sku, CancellationToken ct);

    Task SaveAsync(RecordStockAdjustmentStore.Loaded loaded, StockAdjustment adjustment, CancellationToken ct);
}

public sealed class RecordStockAdjustmentStore(NpgsqlDataSource db) : IRecordStockAdjustmentStore
{
    /// <summary>The stock item plus its row version. Version 0 means "not stored yet".</summary>
    public sealed record Loaded(StockItem Item, int Version);

    public async Task<Loaded> FindAsync(Sku sku, CancellationToken ct)
    {
        await using var command = db.CreateCommand("SELECT on_hand, reserved, version, being_counted FROM stock_items WHERE sku = $1");
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        return await reader.ReadAsync(ct)
            ? new Loaded(StockItem.Restore(sku, reader.GetInt32(0), reader.GetInt32(1), reader.GetBoolean(3)), reader.GetInt32(2))
            : new Loaded(StockItem.Create(sku), 0);
    }

    /// <summary>Writes the new stock on hand and inserts the adjustment, in one transaction.</summary>
    public async Task SaveAsync(Loaded loaded, StockAdjustment adjustment, CancellationToken ct)
    {
        var sku = loaded.Item.Sku;
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        await using (var stock = loaded.Version == 0
            ? new NpgsqlCommand("INSERT INTO stock_items (sku, on_hand, version) VALUES ($1, $2, 1) ON CONFLICT (sku) DO NOTHING", connection, tx)
            : new NpgsqlCommand("UPDATE stock_items SET on_hand = $2, version = version + 1 WHERE sku = $1 AND version = $3", connection, tx))
        {
            stock.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
            stock.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Item.OnHand });
            if (loaded.Version != 0)
            {
                stock.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Version });
            }

            if (await stock.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Stock of {sku} changed while recording an adjustment. Try again.");
            }
        }

        await using (var insert = new NpgsqlCommand(
            "INSERT INTO stock_adjustments (id, sku, reason, quantity, note, status, version) VALUES ($1, $2, $3, $4, $5, $6, 1)", connection, tx))
        {
            insert.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = adjustment.Id.Value });
            insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
            insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = AdjustmentReasons.Text(adjustment.Reason) });
            insert.Parameters.Add(new NpgsqlParameter<int> { TypedValue = adjustment.Quantity.Value });
            insert.Parameters.Add(new NpgsqlParameter<string?> { TypedValue = adjustment.Note.Value });
            insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = StockAdjustmentStatusText.Of(adjustment.Status) });
            await insert.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }
}
