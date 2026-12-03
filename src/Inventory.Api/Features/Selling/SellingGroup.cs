namespace Inventory.Api.Features.Selling;

/// <summary>Sales orders: customers' orders that reserve stock when placed, ship it, or release it when cancelled.</summary>
public static class SellingGroup
{
    public static RouteGroupBuilder Map(IEndpointRouteBuilder parent) =>
        parent.MapGroup("/sales-orders").WithTags("Selling");
}
