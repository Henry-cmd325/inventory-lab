namespace Inventory.Domain.Purchasing;

/// <summary>A receipt or a cancellation reached an order that is already received or cancelled. The API answers 409.</summary>
public sealed class PurchaseOrderNotOpenException(PurchaseOrderId id, string action, PurchaseOrderStatus status)
    : DomainException($"Cannot {action} purchase order {id}: it is {status.ToString().ToLowerInvariant()}.")
{
    public PurchaseOrderStatus Status { get; } = status;
}
