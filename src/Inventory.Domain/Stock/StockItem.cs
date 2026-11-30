namespace Inventory.Domain.Stock;

/// <summary>
/// The stock of one SKU in the warehouse.
/// Rules:
/// <list type="number">
/// <item>Stock on hand can never go negative.</item>
/// <item>Every movement (receipt, issue, reservation or release) moves a valid <see cref="Quantity"/>: between 1 and <see cref="Quantity.Max"/> units.</item>
/// <item>Stock on hand can never exceed <see cref="MaxOnHand"/> units.</item>
/// <item>Reserved stock is never negative and never more than the stock on hand.</item>
/// <item>Only available stock (on hand minus reserved) can be reserved or issued.</item>
/// <item>Only reserved stock can be released.</item>
/// <item>A movement that breaks a rule changes nothing.</item>
/// </list>
/// </summary>
public sealed class StockItem
{
    /// <summary>The largest number of units that can be on hand for one SKU.</summary>
    public const int MaxOnHand = int.MaxValue;

    public Sku Sku { get; }

    /// <summary>Units physically in the warehouse. Never negative.</summary>
    public int OnHand { get; private set; }

    /// <summary>Units promised to someone (for example an order) that cannot be issued to anyone else. Between 0 and <see cref="OnHand"/>.</summary>
    public int Reserved { get; private set; }

    /// <summary>Units that can still be reserved or issued: on hand minus reserved.</summary>
    public int Available => OnHand - Reserved;

    private StockItem(Sku sku, int onHand, int reserved)
    {
        Sku = sku;
        OnHand = onHand;
        Reserved = reserved;
    }

    /// <summary>A new item starts with nothing on hand and nothing reserved.</summary>
    public static StockItem Create(Sku sku) => new(sku, 0, 0);

    /// <summary>Rebuilds an item from storage. The same rules apply: on hand is never negative, and reserved is between 0 and on hand.</summary>
    public static StockItem Restore(Sku sku, int onHand, int reserved = 0)
    {
        if (onHand < 0)
        {
            throw new DomainException($"Stock on hand of {sku} cannot be negative (was {onHand}).");
        }

        if (reserved < 0 || reserved > onHand)
        {
            throw new DomainException($"Reserved stock of {sku} must be between 0 and {onHand} on hand (was {reserved}).");
        }

        return new StockItem(sku, onHand, reserved);
    }

    /// <summary>Goods arrive: on hand grows by <paramref name="quantity"/>.</summary>
    public void Receive(Quantity quantity)
    {
        if (quantity.Value > MaxOnHand - OnHand)
        {
            throw new DomainException($"Receiving {quantity} of {Sku} would exceed the maximum of {MaxOnHand} on hand.");
        }

        OnHand += quantity.Value;
    }

    /// <summary>Goods leave: on hand shrinks by <paramref name="quantity"/>. Only available stock can be issued; reserved units stay.</summary>
    public void Issue(Quantity quantity)
    {
        if (quantity.Value > Available)
        {
            throw new InsufficientStockException(Sku, "issue", quantity.Value, OnHand, Reserved);
        }

        OnHand -= quantity.Value;
    }

    /// <summary>Units are promised: reserved grows by <paramref name="quantity"/>. Only available stock can be reserved.</summary>
    public void Reserve(Quantity quantity)
    {
        if (quantity.Value > Available)
        {
            throw new InsufficientStockException(Sku, "reserve", quantity.Value, OnHand, Reserved);
        }

        Reserved += quantity.Value;
    }

    /// <summary>A promise is cancelled: reserved shrinks by <paramref name="quantity"/>. Only reserved stock can be released.</summary>
    public void Release(Quantity quantity)
    {
        if (quantity.Value > Reserved)
        {
            throw new ReservationExceededException(Sku, quantity.Value, Reserved);
        }

        Reserved -= quantity.Value;
    }
}
