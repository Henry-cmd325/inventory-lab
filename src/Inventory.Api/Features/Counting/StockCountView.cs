using Inventory.Domain.Counting;
using Npgsql;

namespace Inventory.Api.Features.Counting;

// Shared by the slices of the Counting area that answer with a whole count.
// It lives in the area's namespace (not a slice's), so slices still never use each other.

public sealed record StockCountView(Guid Id, string Sku, string Status, int Expected, int? Counted, int? Variance)
{
    public static StockCountView From(StockCount count) => new(
        count.Id.Value, count.Sku.Value, StockCountStatusText.Of(count.Status), count.Expected, count.Counted, count.Variance);
}

/// <summary>The status as it appears in JSON, in query strings and in the <c>stock_counts.status</c> column.</summary>
public static class StockCountStatusText
{
    public static string Of(StockCountStatus status) => status switch
    {
        StockCountStatus.Open => "open",
        StockCountStatus.Posted => "posted",
        StockCountStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>Reads a status; null for an unknown text.</summary>
    public static StockCountStatus? Parse(string? text) => text switch
    {
        "open" => StockCountStatus.Open,
        "posted" => StockCountStatus.Posted,
        "cancelled" => StockCountStatus.Cancelled,
        _ => null,
    };
}
