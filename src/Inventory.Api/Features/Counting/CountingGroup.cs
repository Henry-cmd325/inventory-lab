namespace Inventory.Api.Features.Counting;

/// <summary>Cycle counts: count the units of one SKU on the shelf and correct the stock on hand.</summary>
public static class CountingGroup
{
    public static RouteGroupBuilder Map(IEndpointRouteBuilder parent) =>
        parent.MapGroup("/stock-counts").WithTags("Counting");
}
