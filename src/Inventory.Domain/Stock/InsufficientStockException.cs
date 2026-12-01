namespace Inventory.Domain.Stock;

/// <summary>An issue or a reservation asked for more units than are available. The API answers 409.</summary>
public sealed class InsufficientStockException(Sku sku, string movement, int requested, int onHand, int reserved)
    : DomainException(reserved == 0
        ? $"Cannot {movement} {requested} of {sku}: only {onHand} on hand."
        : $"Cannot {movement} {requested} of {sku}: only {onHand - reserved} available ({onHand} on hand, {reserved} reserved).")
{
    public Sku Sku { get; } = sku;
    public int Requested { get; } = requested;
    public int OnHand { get; } = onHand;
    public int Reserved { get; } = reserved;
}
