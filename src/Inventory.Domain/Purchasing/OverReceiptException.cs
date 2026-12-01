using Inventory.Domain.Stock;

namespace Inventory.Domain.Purchasing;

/// <summary>A receipt brought more units of a SKU than the order still expects. The API answers 409.</summary>
public sealed class OverReceiptException(PurchaseOrderId id, Sku sku, int requested, int outstanding)
    : DomainException($"Cannot receive {requested} of {sku} on purchase order {id}: only {outstanding} outstanding.")
{
    public int Requested { get; } = requested;
    public int Outstanding { get; } = outstanding;
}
