using Inventory.Api.Infrastructure;
using Inventory.Domain.Counting;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Counting.StartStockCount;

public interface IStartStockCountStore
{
    Task<StartStockCountStore.Loaded> FindAsync(Sku sku, CancellationToken ct);

    Task SaveAsync(StartStockCountStore.Loaded loaded, StockCount count, CancellationToken ct);
}

public sealed class StartStockCountStore(NpgsqlDataSource db) : IStartStockCountStore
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

    /// <summary>Freezes the stock item and inserts the count, in one transaction.</summary>
    public async Task SaveAsync(Loaded loaded, StockCount count, CancellationToken ct)
    {
        var sku = loaded.Item.Sku;
        await using var connection = await db.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);

        await using (var stock = loaded.Version == 0
            ? new NpgsqlCommand("INSERT INTO stock_items (sku, on_hand, being_counted, version) VALUES ($1, $2, $3, 1) ON CONFLICT (sku) DO NOTHING", connection, tx)
            : new NpgsqlCommand("UPDATE stock_items SET on_hand = $2, being_counted = $3, version = version + 1 WHERE sku = $1 AND version = $4", connection, tx))
        {
            stock.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
            stock.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Item.OnHand });
            stock.Parameters.Add(new NpgsqlParameter<bool> { TypedValue = loaded.Item.BeingCounted });
            if (loaded.Version != 0)
            {
                stock.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Version });
            }

            if (await stock.ExecuteNonQueryAsync(ct) != 1)
            {
                throw new ConcurrencyConflictException($"Stock of {sku} changed while starting a count. Try again.");
            }
        }

        await using (var insert = new NpgsqlCommand(
            "INSERT INTO stock_counts (id, sku, status, expected, counted, version) VALUES ($1, $2, $3, $4, NULL, 1)", connection, tx))
        {
            insert.Parameters.Add(new NpgsqlParameter<Guid> { TypedValue = count.Id.Value });
            insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
            insert.Parameters.Add(new NpgsqlParameter<string> { TypedValue = StockCountStatusText.Of(count.Status) });
            insert.Parameters.Add(new NpgsqlParameter<int> { TypedValue = count.Expected });
            await insert.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }
}
