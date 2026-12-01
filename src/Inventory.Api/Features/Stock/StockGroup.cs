namespace Inventory.Api.Features.Stock;

/// <summary>Stock levels of each SKU: receipts, issues, reservations and releases.</summary>
public static class StockGroup
{
    public static RouteGroupBuilder Map(IEndpointRouteBuilder parent) =>
        parent.MapGroup("/stock").WithTags("Stock");
}
