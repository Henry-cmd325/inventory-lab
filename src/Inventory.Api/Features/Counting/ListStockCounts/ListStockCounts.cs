using FastSharp.Modules;
using Inventory.Api.Infrastructure;
using Inventory.Domain;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Counting.ListStockCounts;

/// <summary>Lists stock counts, oldest first, optionally only one status and one SKU. Always paged.</summary>
public sealed class ListStockCounts : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapGet("/", Handle).WithName(nameof(ListStockCounts));

    internal static async Task<Ok<Page<StockCountView>>> Handle(
        string? status, string? sku, int? page, int? size, IListStockCountsStore store, CancellationToken ct)
    {
        if (status is not null && StockCountStatusText.Parse(status) is null)
        {
            throw new DomainException($"Status must be open, posted or cancelled (was '{status}').");
        }

        Sku? parsedSku = sku is null ? null : Sku.Parse(sku);
        var paging = PageRequest.From(page, size);
        var (items, total) = await store.ListAsync(status, parsedSku, paging, ct);
        return TypedResults.Ok(new Page<StockCountView>(items, paging.Page, paging.Size, total));
    }
}
