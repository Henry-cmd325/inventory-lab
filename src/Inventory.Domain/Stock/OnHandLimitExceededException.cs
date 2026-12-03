namespace Inventory.Domain.Stock;

/// <summary>
/// A receipt or an adjustment would put more than <see cref="StockItem.MaxOnHand"/> units on hand. The API answers 409: the same
/// request can succeed after units leave.
/// </summary>
public sealed class OnHandLimitExceededException(Sku sku, int requested, int onHand)
    : DomainException($"Cannot add {requested} to {sku}: on hand would exceed the maximum of {StockItem.MaxOnHand} ({onHand} on hand).")
{
    public Sku Sku { get; } = sku;
    public int Requested { get; } = requested;
    public int OnHand { get; } = onHand;
}
