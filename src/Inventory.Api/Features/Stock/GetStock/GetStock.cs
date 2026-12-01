using FastSharp.Modules;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Stock.GetStock;

public sealed record GetStockResponse(string Sku, int OnHand, int Reserved, int Available);

/// <summary>Reads the stock level of one SKU: on hand, reserved and available.</summary>
public sealed class GetStock : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/{sku}", Handle).WithName(nameof(GetStock));

    internal static async Task<Results<Ok<GetStockResponse>, NotFound>> Handle(
        string sku, IGetStockStore store, CancellationToken ct)
    {
        var parsed = Sku.Parse(sku);
        var item = await store.FindAsync(parsed, ct);
        if (item is null)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.Ok(new GetStockResponse(item.Sku.Value, item.OnHand, item.Reserved, item.Available));
    }
}
