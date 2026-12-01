using FastSharp.Modules;
using Inventory.Domain.Purchasing;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Purchasing.CreatePurchaseOrder;

public sealed record CreatePurchaseOrderLine(string? Sku, int Quantity);

public sealed record CreatePurchaseOrderRequest(string? Supplier, IReadOnlyList<CreatePurchaseOrderLine>? Lines);

/// <summary>Places an order with a supplier. Goods are received against it later.</summary>
public sealed class CreatePurchaseOrder : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/", Handle).WithName(nameof(CreatePurchaseOrder));

    internal static async Task<Created<PurchaseOrderView>> Handle(
        CreatePurchaseOrderRequest request, ICreatePurchaseOrderStore store, CancellationToken ct)
    {
        var supplier = Supplier.Parse(request.Supplier);
        var lines = (request.Lines ?? []).Select(l => (Sku.Parse(l.Sku), Quantity.From(l.Quantity))).ToList();
        var order = PurchaseOrder.Create(PurchaseOrderId.From(Guid.NewGuid()), supplier, lines);
        await store.InsertAsync(order, ct);
        return TypedResults.Created($"/purchase-orders/{order.Id}", PurchaseOrderView.From(order));
    }
}
