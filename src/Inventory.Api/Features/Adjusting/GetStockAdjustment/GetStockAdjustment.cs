using FastSharp.Modules;
using Inventory.Domain.Adjusting;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Adjusting.GetStockAdjustment;

/// <summary>Reads one stock adjustment, with its signed change of stock on hand (from the domain).</summary>
public sealed class GetStockAdjustment : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/{id}", Handle).WithName(nameof(GetStockAdjustment));

    internal static async Task<Results<Ok<StockAdjustmentView>, NotFound>> Handle(string id, IGetStockAdjustmentStore store, CancellationToken ct)
    {
        var parsed = StockAdjustmentId.Parse(id);
        var adjustment = await store.FindAsync(parsed, ct);
        return adjustment is null ? TypedResults.NotFound() : TypedResults.Ok(StockAdjustmentView.From(adjustment));
    }
}
