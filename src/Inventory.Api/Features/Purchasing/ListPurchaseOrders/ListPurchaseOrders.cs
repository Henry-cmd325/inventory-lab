using FastSharp.Modules;
using Inventory.Api.Infrastructure;
using Inventory.Domain;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Purchasing.ListPurchaseOrders;

public sealed record PurchaseOrderSummary(Guid Id, string Supplier, string Status, int Lines, int OrderedUnits, int ReceivedUnits);

/// <summary>Lists purchase orders, oldest first, optionally only those with one status. Always paged.</summary>
public sealed class ListPurchaseOrders : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/", Handle).WithName(nameof(ListPurchaseOrders));

    internal static async Task<Ok<Page<PurchaseOrderSummary>>> Handle(
        string? status, int? page, int? size, IListPurchaseOrdersStore store, CancellationToken ct)
    {
        if (status is not null && PurchaseOrderStatusText.Parse(status) is null)
        {
            throw new DomainException($"Status must be open, received or cancelled (was '{status}').");
        }

        var paging = PageRequest.From(page, size);
        var (items, total) = await store.ListAsync(status, paging, ct);
        return TypedResults.Ok(new Page<PurchaseOrderSummary>(items, paging.Page, paging.Size, total));
    }
}
