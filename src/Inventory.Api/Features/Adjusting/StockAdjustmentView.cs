using Inventory.Domain.Adjusting;

namespace Inventory.Api.Features.Adjusting;

// Shared by the slices of the Adjusting area that answer with a whole adjustment.
// It lives in the area's namespace (not a slice's), so slices still never use each other.

/// <summary>One adjustment. <c>Change</c> is the signed change of stock on hand: positive for found units, negative for write-offs.</summary>
public sealed record StockAdjustmentView(Guid Id, string Sku, string Reason, int Quantity, int Change, string? Note, string Status)
{
    public static StockAdjustmentView From(StockAdjustment adjustment) => new(
        adjustment.Id.Value, adjustment.Sku.Value, AdjustmentReasons.Text(adjustment.Reason), adjustment.Quantity.Value,
        adjustment.Change, adjustment.Note.Value, StockAdjustmentStatusText.Of(adjustment.Status));
}

/// <summary>The status as it appears in JSON, in query strings and in the <c>stock_adjustments.status</c> column.</summary>
public static class StockAdjustmentStatusText
{
    public static string Of(StockAdjustmentStatus status) => status switch
    {
        StockAdjustmentStatus.Applied => "applied",
        StockAdjustmentStatus.Reversed => "reversed",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>Reads a status; null for an unknown text.</summary>
    public static StockAdjustmentStatus? Parse(string? text) => text switch
    {
        "applied" => StockAdjustmentStatus.Applied,
        "reversed" => StockAdjustmentStatus.Reversed,
        _ => null,
    };
}
