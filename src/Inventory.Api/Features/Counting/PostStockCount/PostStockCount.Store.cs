using Inventory.Api.Infrastructure;
using Inventory.Domain.Counting;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Counting.PostStockCount;

public interface IPostStockCountStore
{
    Task<PostStockCountStore.Loaded?> FindAsync(StockCountId id, CancellationToken ct);

    Task SaveAsync(PostStockCountStore.Loaded loaded, CancellationToken ct);
}

public sealed class PostStockCountStore(NpgsqlDataSource db) : IPostStockCountStore
{
    /// <summary>The count and the stock item of its SKU, each with its row version.</summary>
    public sealed record Loaded(StockCount Count, int CountVersion, StockItem Stock, int StockVersion);

    public async Task<Loaded?> FindAsync(StockCountId id, CancellationToken ct)
    {
        await using var command = db.CreateCommand("""
            SELECT c.sku, c.status, c.expected, c.counted, c.version, s.on_hand, s.reserved, s.being_counted, s.version
            FROM stock_counts c JOIN stock_items s ON s.sku = c.sku
            WHERE c.id = $1
            """);
        command.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = id.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        var sku = Sku.Parse(reader.GetString(0));
        var count = StockCount.Restore(id, sku, StockCountStatusText.Parse(reader.GetString(1)) ?? (StockCountStatus)(-1),
            reader.GetInt32(2), reader.IsDBNull(3) ? null : reader.GetInt32(3));
        var stock = StockItem.Restore(sku, reader.GetInt32(5), reader.GetInt32(6), reader.GetBoolean(7));
        return new Loaded(count, reader.GetInt32(4), stock, reader.GetInt32(8));
    }

    public async Task SaveAsync(Loaded loaded, CancellationToken ct)
    {
        var (count, stock) = (loaded.Count, loaded.Stock);
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        await using (var update = new NpgsqlCommand("UPDATE stock_counts SET status = $2, version = version + 1 WHERE id = $1 AND version = $3", connection, tx))
        {
            update.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = count.Id.Value });
            update.Parameters.Add(new NpgsqlParameter<string> { TypedValue = StockCountStatusText.Of(count.Status) });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.CountVersion });
            if (await update.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Stock count {count.Id} changed while posting. Try again.");
            }
        }

        await using (var update = new NpgsqlCommand(
            "UPDATE stock_items SET on_hand = $2, being_counted = $3, version = version + 1 WHERE sku = $1 AND version = $4", connection, tx))
        {
            update.Parameters.Add(new NpgsqlParameter<string> { TypedValue = stock.Sku.Value });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = stock.OnHand });
            update.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = stock.BeingCounted });
            update.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.StockVersion });
            if (await update.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Stock of {stock.Sku} changed while posting count {count.Id}. Try again.");
            }
        }

        await tx.CommitAsync(ct);
    }
}
