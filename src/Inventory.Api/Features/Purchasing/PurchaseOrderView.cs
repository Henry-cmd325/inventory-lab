using Inventory.Domain.Purchasing;

namespace Inventory.Api.Features.Purchasing;

// Shared by the slices of the Purchasing area that answer with a whole order.
// It lives in the area's namespace (not a slice's), so slices still never use each other.

public sealed record PurchaseOrderLineView(string Sku, int Ordered, int Received, int Outstanding);

public sealed record PurchaseOrderView(
    Guid Id, string Supplier, string Status, int OrderedUnits, int ReceivedUnits, IReadOnlyList<PurchaseOrderLineView> Lines)
{
    public static PurchaseOrderView From(PurchaseOrder order) => new(
        order.Id.Value,
        order.Supplier.Name,
        PurchaseOrderStatusText.Of(order.Status),
        order.OrderedUnits,
        order.ReceivedUnits,
        order.Lines.Select(l => new PurchaseOrderLineView(l.Sku.Value, l.Ordered, l.Received, l.Outstanding)).ToList());
}

/// <summary>The status as it appears in JSON, in query strings and in the <c>purchase_orders.status</c> column.</summary>
public static class PurchaseOrderStatusText
{
    public static string Of(PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.Open => "open",
        PurchaseOrderStatus.Received => "received",
        PurchaseOrderStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>Reads a status; null for an unknown text.</summary>
    public static PurchaseOrderStatus? Parse(string? text) => text switch
    {
        "open" => PurchaseOrderStatus.Open,
        "received" => PurchaseOrderStatus.Received,
        "cancelled" => PurchaseOrderStatus.Cancelled,
        _ => null,
    };
}
