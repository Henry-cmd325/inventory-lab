namespace Inventory.Domain.Selling;

/// <summary>A shipment or a cancellation reached an order that is already shipped or cancelled. The API answers 409.</summary>
public sealed class SalesOrderNotOpenException(SalesOrderId id, string action, SalesOrderStatus status)
    : DomainException($"Cannot {action} sales order {id}: it is {status.ToString().ToLowerInvariant()}.")
{
    public SalesOrderStatus Status { get; } = status;
}
