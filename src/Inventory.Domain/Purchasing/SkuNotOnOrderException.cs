using Inventory.Domain.Stock;

namespace Inventory.Domain.Purchasing;

/// <summary>A receipt named a SKU that is not on the order. The API answers 409: the request is well formed, the order's lines do not allow it.</summary>
public sealed class SkuNotOnOrderException(PurchaseOrderId id, Sku sku)
    : DomainException($"Purchase order {id} has no line for {sku}.");
