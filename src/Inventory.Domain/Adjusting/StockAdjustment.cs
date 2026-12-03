using Inventory.Domain.Stock;

namespace Inventory.Domain.Adjusting;

/// <summary>
/// A stock adjustment corrects stock on hand outside receipts and issues: units were damaged, expired or lost and are
/// written off, or stray units were found and are added.
/// Rules:
/// <list type="number">
/// <item>The reason decides the direction: damaged, expired and lost take units away; found adds them.</item>
/// <item>An adjustment moves a valid <see cref="Stock.Quantity"/>: between 1 and <see cref="Stock.Quantity.Max"/> units.</item>
/// <item>A note is optional and has at most <see cref="AdjustmentNote.MaxLength"/> characters.</item>
/// <item>An applied adjustment can be reversed once: its units move back the other way. A reversed adjustment cannot be reversed again.</item>
/// <item>The SKU's own rules apply to the adjustment and to its reversal (see <see cref="StockItem"/>): not while the SKU is counted;
/// only available stock can be taken away; on hand stays within <see cref="StockItem.MaxOnHand"/>.</item>
/// <item>An operation that breaks a rule changes nothing: neither the adjustment nor the stock.</item>
/// </list>
/// </summary>
public sealed class StockAdjustment
{
    public StockAdjustmentId Id { get; }

    public Sku Sku { get; }

    public AdjustmentReason Reason { get; }

    /// <summary>How many units the adjustment moves; always positive. The direction comes from <see cref="Reason"/>.</summary>
    public Quantity Quantity { get; }

    public AdjustmentNote Note { get; }

    public StockAdjustmentStatus Status { get; private set; }

    /// <summary>The change of stock on hand when the adjustment was applied: positive for found units, negative for write-offs.</summary>
    public int Change => ChangeOf(Reason, Quantity.Value);

    /// <summary>The direction rule, for reports that read adjustments without restoring them.</summary>
    public static int ChangeOf(AdjustmentReason reason, int quantity) => AdjustmentReasons.Adds(reason) ? quantity : -quantity;

    private StockAdjustment(StockAdjustmentId id, Sku sku, AdjustmentReason reason, Quantity quantity, AdjustmentNote note, StockAdjustmentStatus status)
    {
        Id = id;
        Sku = sku;
        Reason = reason;
        Quantity = quantity;
        Note = note;
        Status = status;
    }

    /// <summary>Adjusts the stock of <paramref name="item"/> for <paramref name="reason"/> and returns the applied adjustment.</summary>
    public static StockAdjustment Apply(StockAdjustmentId id, StockItem item, AdjustmentReason reason, Quantity quantity, AdjustmentNote note)
    {
        var adds = AdjustmentReasons.Adds(reason);
        item.Adjust(quantity, adds, adds ? "add found units to" : "write off");
        return new StockAdjustment(id, item.Sku, reason, quantity, note, StockAdjustmentStatus.Applied);
    }

    /// <summary>The adjustment was a mistake: its units move back the other way. Only an applied adjustment can be reversed.</summary>
    public void Reverse(StockItem item)
    {
        if (Status != StockAdjustmentStatus.Applied)
        {
            throw new AdjustmentAlreadyReversedException(Id);
        }

        if (item.Sku != Sku)
        {
            throw new DomainException($"Stock adjustment {Id} of {Sku} cannot be reversed on the stock of {item.Sku}.");
        }

        item.Adjust(Quantity, !AdjustmentReasons.Adds(Reason), "reverse an adjustment of");
        Status = StockAdjustmentStatus.Reversed;
    }

    /// <summary>Rebuilds an adjustment from storage. The same rules apply: a known reason and status, a valid quantity and note.</summary>
    public static StockAdjustment Restore(
        StockAdjustmentId id, Sku sku, AdjustmentReason reason, int quantity, string? note, StockAdjustmentStatus status)
    {
        if (!Enum.IsDefined(reason))
        {
            throw new DomainException($"Stock adjustment {id} has an unknown reason ({(int)reason}).");
        }

        if (!Enum.IsDefined(status))
        {
            throw new DomainException($"Stock adjustment {id} has an unknown status ({(int)status}).");
        }

        return new StockAdjustment(id, sku, reason, Quantity.From(quantity), AdjustmentNote.From(note), status);
    }
}
