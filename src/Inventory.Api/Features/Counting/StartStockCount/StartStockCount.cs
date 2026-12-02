using FastSharp.Modules;
using Inventory.Domain.Counting;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Counting.StartStockCount;

public sealed record StartStockCountRequest(string? Sku);

/// <summary>
/// Starts a cycle count of one SKU: the stock is frozen (no receipts, issues or reservations) until the count is posted
/// or cancelled, and the count remembers the stock on hand as expected. A SKU never stored starts at zero, so stray units can be found.
/// </summary>
public sealed class StartStockCount : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/", Handle).WithName(nameof(StartStockCount));

    internal static async Task<Created<StockCountView>> Handle(
        StartStockCountRequest request, IStartStockCountStore store, CancellationToken ct)
    {
        var sku = Sku.Parse(request.Sku);
        var loaded = await store.FindAsync(sku, ct);
        loaded.Item.StartCount();                          // one count at a time
        var count = StockCount.Open(StockCountId.From(Guid.NewGuid()), loaded.Item);
        await store.SaveAsync(loaded, count, ct);
        return TypedResults.Created($"/stock-counts/{count.Id}", StockCountView.From(count));
    }
}
