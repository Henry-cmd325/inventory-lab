using FastSharp.Modules;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Stock.ReleaseStock;

public sealed record ReleaseStockRequest(int Quantity);

public sealed record ReleaseStockResponse(string Sku, int OnHand, int Reserved, int Available);

/// <summary>A promise is cancelled and the units become available again. Only reserved stock can be released (the domain enforces it).</summary>
public sealed class ReleaseStock : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{sku}/releases", Handle).WithName(nameof(ReleaseStock));

    internal static async Task<Results<Ok<ReleaseStockResponse>, NotFound>> Handle(
        string sku, ReleaseStockRequest request, IReleaseStockStore store, CancellationToken ct)
    {
        var parsed = Sku.Parse(sku);
        var quantity = Quantity.From(request.Quantity);
        var loaded = await store.FindAsync(parsed, ct);
        if (loaded is null)
        {
            return TypedResults.NotFound();
        }

        loaded.Item.Release(quantity);
        await store.SaveAsync(loaded, ct);
        var item = loaded.Item;
        return TypedResults.Ok(new ReleaseStockResponse(item.Sku.Value, item.OnHand, item.Reserved, item.Available));
    }
}
