using Inventory.Domain.Selling;

namespace Inventory.Api.Features.Selling;

// Shared by the slices of the Selling area that answer with a whole order.
// It lives in the area's namespace (not a slice's), so slices still never use each other.

public sealed record SalesOrderLineView(string Sku, int Quantity);

public sealed record SalesOrderView(Guid Id, string Customer, string Status, int Units, IReadOnlyList<SalesOrderLineView> Lines)
{
    public static SalesOrderView From(SalesOrder order) => new(
        order.Id.Value,
        order.Customer.Name,
        SalesOrderStatusText.Of(order.Status),
        order.Units,
        order.Lines.Select(l => new SalesOrderLineView(l.Sku.Value, l.Quantity.Value)).ToList());
}

/// <summary>The status as it appears in JSON, in query strings and in the <c>sales_orders.status</c> column.</summary>
public static class SalesOrderStatusText
{
    public static string Of(SalesOrderStatus status) => status switch
    {
        SalesOrderStatus.Open => "open",
        SalesOrderStatus.Shipped => "shipped",
        SalesOrderStatus.Cancelled => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>Reads a status; null for an unknown text.</summary>
    public static SalesOrderStatus? Parse(string? text) => text switch
    {
        "open" => SalesOrderStatus.Open,
        "shipped" => SalesOrderStatus.Shipped,
        "cancelled" => SalesOrderStatus.Cancelled,
        _ => null,
    };
}
