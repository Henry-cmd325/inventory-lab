using FastSharp.Modules;
using Inventory.Domain.Selling;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Selling.GetSalesOrder;

/// <summary>Reads one sales order with its lines.</summary>
public sealed class GetSalesOrder : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/{id}", Handle).WithName(nameof(GetSalesOrder));

    internal static async Task<Results<Ok<SalesOrderView>, NotFound>> Handle(
        string id, IGetSalesOrderStore store, CancellationToken ct)
    {
        var parsed = SalesOrderId.Parse(id);
        var order = await store.FindAsync(parsed, ct);
        return order is null ? TypedResults.NotFound() : TypedResults.Ok(SalesOrderView.From(order));
    }
}
