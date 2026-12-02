using FastSharp.Modules;
using Inventory.Domain.Adjusting;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Adjusting.ReverseStockAdjustment;

/// <summary>
/// The adjustment was a mistake: its units move back the other way and it becomes reversed, in one transaction.
/// Only once; not while the SKU is counted; taking found units back needs them to be available.
/// </summary>
public sealed class ReverseStockAdjustment : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{id}/reversal", Handle).WithName(nameof(ReverseStockAdjustment));

    internal static async Task<Results<Ok<StockAdjustmentView>, NotFound>> Handle(
        string id, IReverseStockAdjustmentStore store, CancellationToken ct)
    {
        var parsed = StockAdjustmentId.Parse(id);
        var loaded = await store.FindAsync(parsed, ct);
        if (loaded is null) return TypedResults.NotFound();
        loaded.Adjustment.Reverse(loaded.Stock);   // the adjustment's rule first (not yet reversed), then the stock's
        await store.SaveAsync(loaded, ct);
        return TypedResults.Ok(StockAdjustmentView.From(loaded.Adjustment));
    }
}
