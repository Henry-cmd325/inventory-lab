using FastSharp.Modules;
using Inventory.Domain.Counting;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Counting.GetStockCount;

/// <summary>Reads one stock count: expected, counted and the variance (from the domain).</summary>
public sealed class GetStockCount : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/{id}", Handle).WithName(nameof(GetStockCount));

    internal static async Task<Results<Ok<StockCountView>, NotFound>> Handle(string id, IGetStockCountStore store, CancellationToken ct)
    {
        var parsed = StockCountId.Parse(id);
        var count = await store.FindAsync(parsed, ct);
        return count is null ? TypedResults.NotFound() : TypedResults.Ok(StockCountView.From(count));
    }
}
