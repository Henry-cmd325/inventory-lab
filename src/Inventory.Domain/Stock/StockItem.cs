namespace Inventory.Domain.Stock;

/// <summary>
/// The stock of one SKU in the warehouse.
/// Rules:
/// <list type="number">
/// <item>Stock on hand can never go negative.</item>
/// <item>Every movement (receipt, issue, reservation or release) moves a valid <see cref="Quantity"/>: between 1 and <see cref="Quantity.Max"/> units.</item>
/// <item>Stock on hand can never exceed <see cref="MaxOnHand"/> units. A receipt or adjustment that would pass it is refused because of the stock already on hand, so it could succeed later (409); one movement alone can never pass it, because <see cref="Quantity.Max"/> is far below.</item>
/// <item>Reserved stock is never negative and never more than the stock on hand.</item>
/// <item>Only available stock (on hand minus reserved) can be reserved or issued.</item>
/// <item>Only reserved stock can be released.</item>
/// <item>While a SKU is being counted, it cannot be received, issued or reserved; releases are still allowed. Only one count runs at a time.</item>
/// <item>Posting a count sets stock on hand to the counted quantity, which must cover what is reserved.</item>
/// <item>A sales order reserves its units when it is placed, ships them (they leave on hand and reserved together) or releases them when it is cancelled. Shipping, like issuing, is not allowed while counted; only reserved units can be shipped.</item>
/// <item>A stock adjustment (and its reversal) adds or takes away units under the same rules: not while counted, only available stock can be taken away, on hand stays within <see cref="MaxOnHand"/>.</item>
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

    /// <summary>True while a cycle count of this SKU is open: the stock is frozen.</summary>
    public bool BeingCounted { get; private set; }

    private StockItem(Sku sku, int onHand, int reserved, bool beingCounted)
    {
        Sku = sku;
        OnHand = onHand;
        Reserved = reserved;
        BeingCounted = beingCounted;
    }

    /// <summary>A new item starts with nothing on hand, nothing reserved, and no count running.</summary>
    public static StockItem Create(Sku sku) => new(sku, 0, 0, false);

    /// <summary>Rebuilds an item from storage. The same rules apply: on hand is never negative, and reserved is between 0 and on hand.</summary>
    public static StockItem Restore(Sku sku, int onHand, int reserved = 0, bool beingCounted = false)
    {
        if (onHand < 0)
        {
            throw new DomainException($"Stock on hand of {sku} cannot be negative (was {onHand}).");
        }

        if (reserved < 0 || reserved > onHand)
        {
            throw new DomainException($"Reserved stock of {sku} must be between 0 and {onHand} on hand (was {reserved}).");
        }

        return new StockItem(sku, onHand, reserved, beingCounted);
    }

    /// <summary>Goods arrive: on hand grows by <paramref name="quantity"/>.</summary>
    public void Receive(Quantity quantity)
    {
        EnsureNotBeingCounted("receive");
        if (quantity.Value > MaxOnHand - OnHand)
        {
            throw new OnHandLimitExceededException(Sku, quantity.Value, OnHand);
        }

        OnHand += quantity.Value;
    }

    /// <summary>Goods leave: on hand shrinks by <paramref name="quantity"/>. Only available stock can be issued; reserved units stay.</summary>
    public void Issue(Quantity quantity)
    {
        EnsureNotBeingCounted("issue");
        if (quantity.Value > Available)
        {
            throw new InsufficientStockException(Sku, "issue", quantity.Value, OnHand, Reserved);
        }

        OnHand -= quantity.Value;
    }

    /// <summary>Units are promised: reserved grows by <paramref name="quantity"/>. Only available stock can be reserved.</summary>
    public void Reserve(Quantity quantity)
    {
        CheckReserve(quantity);
        Reserved += quantity.Value;
    }

    /// <summary>Throws what <see cref="Reserve"/> would throw, and changes nothing. A sales order checks every line before it reserves any.</summary>
    internal void CheckReserve(Quantity quantity)
    {
        EnsureNotBeingCounted("reserve");
        if (quantity.Value > Available)
        {
            throw new InsufficientStockException(Sku, "reserve", quantity.Value, OnHand, Reserved);
        }
    }

    /// <summary>A promise is cancelled: reserved shrinks by <paramref name="quantity"/>. Only reserved stock can be released.</summary>
    public void Release(Quantity quantity)
    {
        CheckRelease(quantity);
        Reserved -= quantity.Value;
    }

    /// <summary>Throws what <see cref="Release"/> would throw, and changes nothing.</summary>
    internal void CheckRelease(Quantity quantity)
    {
        if (quantity.Value > Reserved)
        {
            throw new ReservationExceededException(Sku, "release", quantity.Value, Reserved);
        }
    }

    /// <summary>
    /// Reserved units leave the warehouse: on hand and reserved both shrink by <paramref name="quantity"/>. Only
    /// <see cref="Selling.SalesOrder"/> calls it, for units it reserved. Not while the SKU is counted; only reserved units can be shipped.
    /// </summary>
    internal void Ship(Quantity quantity)
    {
        CheckShip(quantity);
        OnHand -= quantity.Value;
        Reserved -= quantity.Value;
    }

    /// <summary>Throws what <see cref="Ship"/> would throw, and changes nothing.</summary>
    internal void CheckShip(Quantity quantity)
    {
        EnsureNotBeingCounted("ship");
        if (quantity.Value > Reserved)
        {
            throw new ReservationExceededException(Sku, "ship", quantity.Value, Reserved);
        }
    }

    /// <summary>
    /// A stock adjustment adds units (<paramref name="add"/>) or takes them away. Only <see cref="Adjusting.StockAdjustment"/> calls it:
    /// the adjustment's reason decides the direction. Not while the SKU is counted; only available stock can be taken away;
    /// on hand stays within <see cref="MaxOnHand"/>. <paramref name="action"/> names the operation in error messages.
    /// </summary>
    internal void Adjust(Quantity quantity, bool add, string action)
    {
        EnsureNotBeingCounted(action);
        if (add && quantity.Value > MaxOnHand - OnHand)
        {
            throw new OnHandLimitExceededException(Sku, quantity.Value, OnHand);
        }

        if (!add && quantity.Value > Available)
        {
            throw new InsufficientStockException(Sku, action, quantity.Value, OnHand, Reserved);
        }

        OnHand += add ? quantity.Value : -quantity.Value;
    }

    /// <summary>A cycle count starts: the stock is frozen until the count is posted or cancelled. Only one count runs at a time.</summary>
    public void StartCount()
    {
        EnsureNotBeingCounted("start a count of");
        BeingCounted = true;
    }

    /// <summary>
    /// A count is posted: stock on hand becomes <paramref name="counted"/> and the stock is no longer frozen.
    /// The counted units must cover what is reserved; release reservations first otherwise.
    /// </summary>
    public void PostCount(CountedQuantity counted)
    {
        EnsureBeingCounted("post a count");
        if (counted.Value < Reserved)
        {
            throw new CountBelowReservedException(Sku, counted.Value, Reserved);
        }

        OnHand = counted.Value;
        BeingCounted = false;
    }

    /// <summary>A count is cancelled: the stock is no longer frozen and on hand does not change.</summary>
    public void CancelCount()
    {
        EnsureBeingCounted("cancel a count");
        BeingCounted = false;
    }

    private void EnsureNotBeingCounted(string action)
    {
        if (BeingCounted)
        {
            throw new StockBeingCountedException(Sku, action);
        }
    }

    private void EnsureBeingCounted(string action)
    {
        if (!BeingCounted)
        {
            throw new StockNotBeingCountedException(Sku, action);
        }
    }
}
