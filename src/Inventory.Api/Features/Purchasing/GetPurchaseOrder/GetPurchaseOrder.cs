using FastSharp.Modules;
using Inventory.Domain.Purchasing;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Purchasing.GetPurchaseOrder;

/// <summary>Reads one purchase order with its lines: ordered, received and outstanding units.</summary>
public sealed class GetPurchaseOrder : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/{id}", Handle).WithName(nameof(GetPurchaseOrder));

    internal static async Task<Results<Ok<PurchaseOrderView>, NotFound>> Handle(
        string id, IGetPurchaseOrderStore store, CancellationToken ct)
    {
        var parsed = PurchaseOrderId.Parse(id);
        var order = await store.FindAsync(parsed, ct);
        return order is null ? TypedResults.NotFound() : TypedResults.Ok(PurchaseOrderView.From(order));
    }
}
