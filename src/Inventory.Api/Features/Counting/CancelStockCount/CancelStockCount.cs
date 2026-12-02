using FastSharp.Modules;
using Inventory.Domain.Counting;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Counting.CancelStockCount;

/// <summary>The count is abandoned: stock on hand does not change and the stock is no longer frozen, in one transaction.</summary>
public sealed class CancelStockCount : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{id}/cancellation", Handle).WithName(nameof(CancelStockCount));

    internal static async Task<Results<Ok<StockCountView>, NotFound>> Handle(
        string id, ICancelStockCountStore store, CancellationToken ct)
    {
        var parsed = StockCountId.Parse(id);
        var loaded = await store.FindAsync(parsed, ct);
        if (loaded is null) return TypedResults.NotFound();
        loaded.Count.Cancel();          // the count's rule first: only an open count
        loaded.Stock.CancelCount();     // then the stock's: unfreeze
        await store.SaveAsync(loaded, ct);
        return TypedResults.Ok(StockCountView.From(loaded.Count));
    }
}
