using Inventory.Domain.Stock;

namespace Inventory.Domain.Purchasing;

/// <summary>
/// An order placed with a supplier for one or more SKUs. Goods arrive against it, possibly in several deliveries.
/// Rules:
/// <list type="number">
/// <item>An order has between 1 and <see cref="MaxLines"/> lines, and each SKU appears on at most one line.</item>
/// <item>Each line orders a valid <see cref="Quantity"/>: between 1 and <see cref="Quantity.Max"/> units.</item>
/// <item>Received units of a line are never negative and never more than ordered: a receipt can bring at most the outstanding units.</item>
/// <item>Only SKUs on the order can be received against it. Naming another SKU is a bad request (400), even on a closed order.</item>
/// <item>Only an open order accepts receipts or a cancellation.</item>
/// <item>An order becomes received when every line is received in full, and only then.</item>
/// <item>A cancelled order keeps what was already received; its outstanding units are no longer expected.</item>
/// <item>An operation that breaks a rule changes nothing.</item>
/// </list>
/// </summary>
public sealed class PurchaseOrder
{
    /// <summary>The largest number of lines one order can have.</summary>
    public const int MaxLines = 50;

    private readonly List<PurchaseOrderLine> lines;

    public PurchaseOrderId Id { get; }

    public Supplier Supplier { get; }

    public PurchaseOrderStatus Status { get; private set; }

    /// <summary>The lines in the order they were placed.</summary>
    public IReadOnlyList<PurchaseOrderLine> Lines => lines;

    /// <summary>Units ordered over all lines.</summary>
    public int OrderedUnits => lines.Sum(l => l.Ordered);

    /// <summary>Units received over all lines.</summary>
    public int ReceivedUnits => lines.Sum(l => l.Received);

    private PurchaseOrder(PurchaseOrderId id, Supplier supplier, PurchaseOrderStatus status, List<PurchaseOrderLine> lines)
    {
        Id = id;
        Supplier = supplier;
        Status = status;
        this.lines = lines;
    }

    /// <summary>Places a new open order. Nothing is received yet.</summary>
    public static PurchaseOrder Create(PurchaseOrderId id, Supplier supplier, IReadOnlyList<(Sku Sku, Quantity Quantity)> orderLines)
    {
        CheckLines(orderLines.Select(l => l.Sku).ToList());
        return new PurchaseOrder(id, supplier, PurchaseOrderStatus.Open,
            orderLines.Select(l => new PurchaseOrderLine(l.Sku, l.Quantity.Value, 0)).ToList());
    }

    /// <summary>Rebuilds an order from storage. The same rules apply, including "received only when every line is received in full".</summary>
    public static PurchaseOrder Restore(
        PurchaseOrderId id, Supplier supplier, PurchaseOrderStatus status, IReadOnlyList<(Sku Sku, int Ordered, int Received)> storedLines)
    {
        if (!Enum.IsDefined(status))
        {
            throw new DomainException($"Purchase order {id} has an unknown status ({(int)status}).");
        }

        CheckLines(storedLines.Select(l => l.Sku).ToList());
        foreach (var (sku, ordered, received) in storedLines)
        {
            Quantity.From(ordered);
            if (received < 0 || received > ordered)
            {
                throw new DomainException($"Received units of {sku} on purchase order {id} must be between 0 and {ordered} (was {received}).");
            }
        }

        var complete = storedLines.All(l => l.Received == l.Ordered);
        if (status != PurchaseOrderStatus.Cancelled && complete != (status == PurchaseOrderStatus.Received))
        {
            throw new DomainException($"Purchase order {id} cannot be {status.ToString().ToLowerInvariant()} when {(complete ? "every" : "not every")} line is received in full.");
        }

        return new PurchaseOrder(id, supplier, status, storedLines.Select(l => new PurchaseOrderLine(l.Sku, l.Ordered, l.Received)).ToList());
    }

    /// <summary>A delivery arrives: the line of <paramref name="sku"/> receives <paramref name="quantity"/> more units. When nothing is outstanding any more, the order is received.</summary>
    public void Receive(Sku sku, Quantity quantity)
    {
        // A SKU that is not on the order is a bad request whatever the order's state (lines never change): check it first.
        var index = lines.FindIndex(l => l.Sku == sku);
        if (index < 0)
        {
            throw new DomainException($"Purchase order {Id} has no line for {sku}.");
        }

        EnsureOpen("receive goods on");

        var line = lines[index];
        if (quantity.Value > line.Outstanding)
        {
            throw new OverReceiptException(Id, sku, quantity.Value, line.Outstanding);
        }

        lines[index] = line with { Received = line.Received + quantity.Value };
        if (lines.TrueForAll(l => l.Outstanding == 0))
        {
            Status = PurchaseOrderStatus.Received;
        }
    }

    /// <summary>The buyer no longer expects the outstanding units. What was received stays received.</summary>
    public void Cancel()
    {
        EnsureOpen("cancel");
        Status = PurchaseOrderStatus.Cancelled;
    }

    private void EnsureOpen(string action)
    {
        if (Status != PurchaseOrderStatus.Open)
        {
            throw new PurchaseOrderNotOpenException(Id, action, Status);
        }
    }

    private static void CheckLines(List<Sku> skus)
    {
        if (skus.Count is 0 or > MaxLines)
        {
            throw new DomainException($"A purchase order must have 1 to {MaxLines} lines (was {skus.Count}).");
        }

        var duplicate = skus.GroupBy(s => s).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new DomainException($"SKU {duplicate.Key} appears on more than one line.");
        }
    }
}
