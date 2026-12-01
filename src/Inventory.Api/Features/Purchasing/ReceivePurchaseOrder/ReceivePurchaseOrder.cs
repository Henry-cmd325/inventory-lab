using FastSharp.Modules;
using Inventory.Domain.Purchasing;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Purchasing.ReceivePurchaseOrder;

public sealed record ReceivePurchaseOrderRequest(string? Sku, int Quantity);

public sealed record ReceivePurchaseOrderResponse(PurchaseOrderView Order, int OnHand);

/// <summary>
/// A delivery arrives against a purchase order: the order line records it and the units go on hand in stock,
/// both in one transaction. Creates the stock item the first time a SKU arrives.
/// </summary>
public sealed class ReceivePurchaseOrder : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{id}/receipts", Handle).WithName(nameof(ReceivePurchaseOrder));

    internal static async Task<Results<Ok<ReceivePurchaseOrderResponse>, NotFound>> Handle(
        string id, ReceivePurchaseOrderRequest request, IReceivePurchaseOrderStore store, CancellationToken ct)
    {
        var parsed = PurchaseOrderId.Parse(id);
        var sku = Sku.Parse(request.Sku);
        var quantity = Quantity.From(request.Quantity);
        var loaded = await store.FindAsync(parsed, sku, ct);
        if (loaded is null) return TypedResults.NotFound();
        loaded.Order.Receive(sku, quantity);   // the order's rules first: open, SKU on order, not more than outstanding
        loaded.Stock.Receive(quantity);        // then the stock's rules
        await store.SaveAsync(loaded, ct);
        return TypedResults.Ok(new ReceivePurchaseOrderResponse(PurchaseOrderView.From(loaded.Order), loaded.Stock.OnHand));
    }
}
