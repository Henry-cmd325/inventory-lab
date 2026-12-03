using FastSharp.Modules;
using Inventory.Domain.Adjusting;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Inventory.Api.Features.Adjusting.RecordStockAdjustment;

public sealed record RecordStockAdjustmentRequest(string? Sku, string? Reason, int Quantity, string? Note);

/// <summary>
/// Records a stock adjustment and changes stock on hand in one transaction: damaged, expired and lost units are written off
/// (only available stock), found units are added. A SKU never stored has nothing on hand: found units create it, a write-off answers 409.
/// </summary>
public sealed class RecordStockAdjustment : IEndpoint
{
    public static void Map(IEndpointRouteBuilder app) =>
        app.MapPost("/", Handle).WithName(nameof(RecordStockAdjustment));

    internal static async Task<Created<StockAdjustmentView>> Handle(
        RecordStockAdjustmentRequest request, IRecordStockAdjustmentStore store, CancellationToken ct)
    {
        var sku = Sku.Parse(request.Sku);                    // parse every input first: bad input is 400 whatever is stored
        var reason = AdjustmentReasons.Parse(request.Reason);
        var quantity = Quantity.From(request.Quantity);
        var note = AdjustmentNote.From(request.Note);
        var loaded = await store.FindAsync(sku, ct);
        var adjustment = StockAdjustment.Apply(StockAdjustmentId.From(Guid.NewGuid()), loaded.Item, reason, quantity, note);
        await store.SaveAsync(loaded, adjustment, ct);
        return TypedResults.Created($"/stock-adjustments/{adjustment.Id}", StockAdjustmentView.From(adjustment));
    }
}
