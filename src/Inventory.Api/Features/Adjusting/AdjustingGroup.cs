namespace Inventory.Api.Features.Adjusting;

/// <summary>Stock adjustments: write off damaged, expired or lost units, add found units, and reverse a mistake.</summary>
public static class AdjustingGroup
{
    public static RouteGroupBuilder Map(IEndpointRouteBuilder parent) =>
        parent.MapGroup("/stock-adjustments").WithTags("Adjusting");
}
