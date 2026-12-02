using FastSharp.Modules;
using Inventory.Api.Infrastructure;
using Inventory.Domain;
using Inventory.Domain.Adjusting;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Adjusting.ListStockAdjustments;

/// <summary>Lists stock adjustments, oldest first, optionally only one SKU, one reason and one status. Always paged.</summary>
public sealed class ListStockAdjustments : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/", Handle).WithName(nameof(ListStockAdjustments));

    internal static async Task<Ok<Page<StockAdjustmentView>>> Handle(
        string? sku, string? reason, string? status, int? page, int? size, IListStockAdjustmentsStore store, CancellationToken ct)
    {
        Sku? parsedSku = sku is null ? null : Sku.Parse(sku);
        AdjustmentReason? parsedReason = reason is null ? null : AdjustmentReasons.Parse(reason);
        if (status is not null && StockAdjustmentStatusText.Parse(status) is null)
        {
            throw new DomainException($"Status must be applied or reversed (was '{status}').");
        }

        var paging = PageRequest.From(page, size);
        var (items, total) = await store.ListAsync(parsedSku, parsedReason, status, paging, ct);
        return TypedResults.Ok(new Page<StockAdjustmentView>(items, paging.Page, paging.Size, total));
    }
}
