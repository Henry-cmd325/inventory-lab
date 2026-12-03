using FastSharp.Modules;
using Inventory.Domain;
using Inventory.Domain.Selling;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Selling.PlaceSalesOrder;

public sealed record PlaceSalesOrderLine(string? Sku, int? Quantity);

public sealed record PlaceSalesOrderRequest(string? Customer, IReadOnlyList<PlaceSalesOrderLine>? Lines);

/// <summary>A customer places an order: every line's units are reserved on its stock item in the same transaction, or none.</summary>
public sealed class PlaceSalesOrder : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/", Handle).WithName(nameof(PlaceSalesOrder));

    internal static async Task<Created<SalesOrderView>> Handle(
        PlaceSalesOrderRequest request, IPlaceSalesOrderStore store, CancellationToken ct)
    {
        var customer = Customer.Parse(request.Customer);
        var lines = (request.Lines ?? []).Select(l => (
            Sku.Parse(l.Sku),
            Quantity.From(l.Quantity ?? throw new DomainException("Quantity is required.")))).ToList();
        var loaded = await store.FindStockAsync(lines.Select(l => l.Item1).Distinct().ToList(), ct);
        var order = SalesOrder.Place(SalesOrderId.From(Guid.NewGuid()), customer, lines, loaded.Items);
        await store.InsertAsync(order, loaded, ct);
        return TypedResults.Created($"/sales-orders/{order.Id}", SalesOrderView.From(order));
    }
}
