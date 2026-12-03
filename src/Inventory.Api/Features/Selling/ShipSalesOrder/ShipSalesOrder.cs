using FastSharp.Modules;
using Inventory.Domain.Selling;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Selling.ShipSalesOrder;

/// <summary>The order ships: every line's reserved units leave on hand, in one transaction with the order. Not while a SKU is counted.</summary>
public sealed class ShipSalesOrder : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{id}/shipment", Handle).WithName(nameof(ShipSalesOrder));

    internal static async Task<Results<Ok<SalesOrderView>, NotFound>> Handle(
        string id, IShipSalesOrderStore store, CancellationToken ct)
    {
        var parsed = SalesOrderId.Parse(id);
        var loaded = await store.FindAsync(parsed, ct);
        if (loaded is null) return TypedResults.NotFound();
        loaded.Order.Ship(loaded.Stock);   // the order's rules first (open), then every line's stock rules
        await store.SaveAsync(loaded, ct);
        return TypedResults.Ok(SalesOrderView.From(loaded.Order));
    }
}
