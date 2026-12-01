using FastSharp.Modules;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Stock.ReserveStock;

public sealed record ReserveStockRequest(int Quantity);

public sealed record ReserveStockResponse(string Sku, int OnHand, int Reserved, int Available);

/// <summary>Units are promised (for example to an order). Only available stock can be reserved (the domain enforces it).</summary>
public sealed class ReserveStock : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{sku}/reservations", Handle).WithName(nameof(ReserveStock));

    internal static async Task<Results<Ok<ReserveStockResponse>, NotFound>> Handle(
        string sku, ReserveStockRequest request, IReserveStockStore store, CancellationToken ct)
    {
        var parsed = Sku.Parse(sku);
        var quantity = Quantity.From(request.Quantity);
        var loaded = await store.FindAsync(parsed, ct);
        if (loaded is null)
        {
            return TypedResults.NotFound();
        }

        loaded.Item.Reserve(quantity);
        await store.SaveAsync(loaded, ct);
        var item = loaded.Item;
        return TypedResults.Ok(new ReserveStockResponse(item.Sku.Value, item.OnHand, item.Reserved, item.Available));
    }
}
