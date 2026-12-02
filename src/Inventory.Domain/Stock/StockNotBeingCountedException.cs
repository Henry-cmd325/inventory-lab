namespace Inventory.Domain.Stock;

/// <summary>A count was posted or cancelled for a SKU that is not being counted. The API answers 409.</summary>
public sealed class StockNotBeingCountedException(Sku sku, string action)
    : DomainException($"Cannot {action} for {sku}: it is not being counted.")
{
    public Sku Sku { get; } = sku;
}
