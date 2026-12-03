using FastSharp.Modules;
using Inventory.Api.Infrastructure;
using Inventory.Domain;
using Inventory.Domain.Selling;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Selling.ListSalesOrders;

public sealed record SalesOrderSummary(Guid Id, string Customer, string Status, int Lines, int Units);

/// <summary>Lists sales orders, oldest first, optionally only one customer's or one status. Always paged.</summary>
public sealed class ListSalesOrders : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/", Handle).WithName(nameof(ListSalesOrders));

    internal static async Task<Ok<Page<SalesOrderSummary>>> Handle(
        string? customer, string? status, int? page, int? size, IListSalesOrdersStore store, CancellationToken ct)
    {
        var parsedCustomer = customer is null ? (Customer?)null : Customer.Parse(customer);
        if (status is not null && SalesOrderStatusText.Parse(status) is null)
        {
            throw new DomainException($"Status must be open, shipped or cancelled (was '{status}').");
        }

        var paging = PageRequest.From(page, size);
        var (items, total) = await store.ListAsync(parsedCustomer?.Name, status, paging, ct);
        return TypedResults.Ok(new Page<SalesOrderSummary>(items, paging.Page, paging.Size, total));
    }
}
