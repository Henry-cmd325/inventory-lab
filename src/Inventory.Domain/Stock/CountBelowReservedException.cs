namespace Inventory.Domain.Stock;

/// <summary>A count found fewer units than are reserved, so the reservations could not be kept. The API answers 409.</summary>
public sealed class CountBelowReservedException(Sku sku, int counted, int reserved)
    : DomainException($"Cannot post a count of {counted} for {sku}: {reserved} are reserved. Release at least {reserved - counted} first.")
{
    public Sku Sku { get; } = sku;
    public int Counted { get; } = counted;
    public int Reserved { get; } = reserved;
}
