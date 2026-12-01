namespace Inventory.Domain.Stock;

/// <summary>A receipt, issue or reservation reached a SKU that is being counted, or a second count was started. The API answers 409.</summary>
public sealed class StockBeingCountedException(Sku sku, string action)
    : DomainException($"Cannot {action} {sku}: it is being counted. Post or cancel the count first.")
{
    public Sku Sku { get; } = sku;
}
