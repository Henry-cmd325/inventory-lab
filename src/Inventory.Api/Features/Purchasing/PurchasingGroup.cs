namespace Inventory.Api.Features.Purchasing;

/// <summary>Purchase orders: goods ordered from suppliers and received against those orders.</summary>
public static class PurchasingGroup
{
    public static RouteGroupBuilder Map(IEndpointRouteBuilder parent) =>
        parent.MapGroup("/purchase-orders").WithTags("Purchasing");
}
