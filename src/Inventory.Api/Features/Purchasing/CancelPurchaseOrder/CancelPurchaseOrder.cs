using FastSharp.Modules;
using Inventory.Domain.Purchasing;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Purchasing.CancelPurchaseOrder;

/// <summary>The buyer no longer expects the outstanding units. Only an open order can be cancelled (the domain enforces it).</summary>
public sealed class CancelPurchaseOrder : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{id}/cancellation", Handle).WithName(nameof(CancelPurchaseOrder));

    internal static async Task<Results<Ok<PurchaseOrderView>, NotFound>> Handle(
        string id, ICancelPurchaseOrderStore store, CancellationToken ct)
    {
        var parsed = PurchaseOrderId.Parse(id);
        var loaded = await store.FindAsync(parsed, ct);
        if (loaded is null) return TypedResults.NotFound();
        loaded.Order.Cancel();
        await store.SaveAsync(loaded, ct);
        return TypedResults.Ok(PurchaseOrderView.From(loaded.Order));
    }
}
