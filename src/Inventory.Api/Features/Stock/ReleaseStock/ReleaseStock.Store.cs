using Inventory.Api.Infrastructure;
using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Stock.ReleaseStock;

public interface IReleaseStockStore
{
    Task<ReleaseStockStore.Loaded?> FindAsync(Sku sku, CancellationToken ct);

    Task SaveAsync(ReleaseStockStore.Loaded loaded, CancellationToken ct);
}

public sealed class ReleaseStockStore(NpgsqlDataSource db) : IReleaseStockStore
{
    /// <summary>The item plus the row version read from the database.</summary>
    public sealed record Loaded(StockItem Item, int Version);

    public async Task<Loaded?> FindAsync(Sku sku, CancellationToken ct)
    {
        await using var command = db.CreateCommand("SELECT on_hand, reserved, version, being_counted FROM stock_items WHERE sku = $1");
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        return new Loaded(StockItem.Restore(sku, reader.GetInt32(0), reader.GetInt32(1), reader.GetBoolean(3)), reader.GetInt32(2));
    }

    public async Task SaveAsync(Loaded loaded, CancellationToken ct)
    {
        await using var command = db.CreateCommand(
            "UPDATE stock_items SET reserved = $2, version = version + 1 WHERE sku = $1 AND version = $3");
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = loaded.Item.Sku.Value });
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Item.Reserved });
        command.Parameters.Add(new NpgsqlParameter<int> { TypedValue = loaded.Version });

        if (await command.ExecuteNonQueryAsync(ct) != 1)
        {
            throw new ConcurrencyConflictException($"Stock of {loaded.Item.Sku} changed while releasing. Try again.");
        }
    }
}
