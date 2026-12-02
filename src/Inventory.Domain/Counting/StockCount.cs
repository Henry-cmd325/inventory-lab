using Inventory.Domain.Stock;

namespace Inventory.Domain.Counting;

/// <summary>
/// A cycle count of one SKU: someone counts the units on the shelf, and the count corrects the stock on hand.
/// Rules:
/// <list type="number">
/// <item>A count remembers the stock on hand when it started (expected). Expected is never negative.</item>
/// <item>The counted quantity is zero or more. It can be recorded, and corrected, only while the count is open.</item>
/// <item>A count can be posted only once a counted quantity is recorded.</item>
/// <item>Only an open count can be posted or cancelled.</item>
/// <item>The variance is counted minus expected: positive means units were found, negative means units were lost.</item>
/// <item>An operation that breaks a rule changes nothing.</item>
/// </list>
/// The SKU's own rules while it is counted (no receipts, issues or reservations; a posting sets on hand) live in <see cref="StockItem"/>.
/// </summary>
public sealed class StockCount
{
    public StockCountId Id { get; }

    public Sku Sku { get; }

    /// <summary>Stock on hand when the count started.</summary>
    public int Expected { get; }

    /// <summary>Units found on the shelf; null until someone records them.</summary>
    public int? Counted { get; private set; }

    public StockCountStatus Status { get; private set; }

    /// <summary>Counted minus expected; null until a counted quantity is recorded.</summary>
    public int? Variance => VarianceOf(Expected, Counted);

    /// <summary>The variance rule, for reports that read counts without restoring them: counted minus expected, null while nothing is counted.</summary>
    public static int? VarianceOf(int expected, int? counted) => counted - expected;

    private StockCount(StockCountId id, Sku sku, int expected, int? counted, StockCountStatus status)
    {
        Id = id;
        Sku = sku;
        Expected = expected;
        Counted = counted;
        Status = status;
    }

    /// <summary>Starts an open count of <paramref name="item"/>; expected is its stock on hand now.</summary>
    public static StockCount Open(StockCountId id, StockItem item) => new(id, item.Sku, item.OnHand, null, StockCountStatus.Open);

    /// <summary>Rebuilds a count from storage. The same rules apply: expected and counted are never negative, and a posted count has a counted quantity.</summary>
    public static StockCount Restore(StockCountId id, Sku sku, StockCountStatus status, int expected, int? counted)
    {
        if (!Enum.IsDefined(status))
        {
            throw new DomainException($"Stock count {id} has an unknown status ({(int)status}).");
        }

        if (expected < 0)
        {
            throw new DomainException($"Expected stock of count {id} cannot be negative (was {expected}).");
        }

        if (counted < 0)
        {
            throw new DomainException($"Counted quantity of count {id} cannot be negative (was {counted}).");
        }

        if (status == StockCountStatus.Posted && counted is null)
        {
            throw new DomainException($"Stock count {id} cannot be posted without a counted quantity.");
        }

        return new StockCount(id, sku, expected, counted, status);
    }

    /// <summary>Someone counted the shelf. Recording again replaces the earlier result. Only an open count accepts a result.</summary>
    public void Record(CountedQuantity counted)
    {
        EnsureOpen("record a result on");
        Counted = counted.Value;
    }

    /// <summary>The counted quantity becomes final. Needs an open count with a recorded result. Returns the counted quantity, which becomes stock on hand.</summary>
    public CountedQuantity Post()
    {
        EnsureOpen("post");
        if (Counted is not { } counted)
        {
            throw new CountNotRecordedException(Id);
        }

        Status = StockCountStatus.Posted;
        return CountedQuantity.From(counted);
    }

    /// <summary>The count is abandoned. Only an open count can be cancelled.</summary>
    public void Cancel()
    {
        EnsureOpen("cancel");
        Status = StockCountStatus.Cancelled;
    }

    private void EnsureOpen(string action)
    {
        if (Status != StockCountStatus.Open)
        {
            throw new StockCountNotOpenException(Id, action, Status);
        }
    }
}
