using Inventory.Domain.Stock;
using Npgsql;

namespace Inventory.Api.Features.Stock.GetStock;

public interface IGetStockStore
{
    Task<StockItem?> FindAsync(Sku sku, CancellationToken ct);
}

/// <summary>Read only: no row version, because nothing is written.</summary>
public sealed class GetStockStore(NpgsqlDataSource db) : IGetStockStore
{
    public async Task<StockItem?> FindAsync(Sku sku, CancellationToken ct)
    {
        await using var command = db.CreateCommand("SELECT on_hand, reserved, being_counted FROM stock_items WHERE sku = $1");
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = sku.Value });
        await using var reader = await command.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            return null;
        }

        return StockItem.Restore(sku, reader.GetInt32(0), reader.GetInt32(1), reader.GetBoolean(2));
    }
}
