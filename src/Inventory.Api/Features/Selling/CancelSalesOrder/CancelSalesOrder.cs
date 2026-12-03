using FastSharp.Modules;
using Inventory.Domain.Selling;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Selling.CancelSalesOrder;

/// <summary>The customer cancels: every line's reserved units are released, in one transaction with the order. Allowed while a SKU is counted.</summary>
public sealed class CancelSalesOrder : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{id}/cancellation", Handle).WithName(nameof(CancelSalesOrder));

    internal static async Task<Results<Ok<SalesOrderView>, NotFound>> Handle(
        string id, ICancelSalesOrderStore store, CancellationToken ct)
    {
        var parsed = SalesOrderId.Parse(id);
        var loaded = await store.FindAsync(parsed, ct);
        if (loaded is null) return TypedResults.NotFound();
        loaded.Order.Cancel(loaded.Stock);   // the order's rules first (open), then every line's stock rules
        await store.SaveAsync(loaded, ct);
        return TypedResults.Ok(SalesOrderView.From(loaded.Order));
    }
}
