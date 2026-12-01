using FastSharp.Modules;
using Inventory.Domain.Counting;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Counting.PostStockCount;

public sealed record PostStockCountResponse(StockCountView Count, int OnHand, int Reserved, int Available);

/// <summary>
/// The count becomes final: stock on hand is set to the counted quantity and the stock is no longer frozen, in one transaction.
/// The counted units must cover what is reserved.
/// </summary>
public sealed class PostStockCount : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/{id}/posting", Handle).WithName(nameof(PostStockCount));

    internal static async Task<Results<Ok<PostStockCountResponse>, NotFound>> Handle(
        string id, IPostStockCountStore store, CancellationToken ct)
    {
        var parsed = StockCountId.Parse(id);
        var loaded = await store.FindAsync(parsed, ct);
        if (loaded is null) return TypedResults.NotFound();
        var counted = loaded.Count.Post();     // the count's rules first: open, result recorded
        loaded.Stock.PostCount(counted);       // then the stock's: being counted, counted covers reserved
        await store.SaveAsync(loaded, ct);
        var stock = loaded.Stock;
        return TypedResults.Ok(new PostStockCountResponse(StockCountView.From(loaded.Count), stock.OnHand, stock.Reserved, stock.Available));
    }
}
