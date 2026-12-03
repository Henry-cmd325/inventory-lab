namespace Inventory.Domain.Stock;

/// <summary>A release or a shipment asked for more units than are reserved. The API answers 409.</summary>
public sealed class ReservationExceededException(Sku sku, string movement, int requested, int reserved)
    : DomainException($"Cannot {movement} {requested} of {sku}: only {reserved} reserved.")
{
    public Sku Sku { get; } = sku;
    public int Requested { get; } = requested;
    public int Reserved { get; } = reserved;
}
