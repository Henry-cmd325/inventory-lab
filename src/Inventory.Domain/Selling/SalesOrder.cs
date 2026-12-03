using Inventory.Domain.Stock;

namespace Inventory.Domain.Selling;

/// <summary>
/// A customer's order for one or more SKUs. Placing it reserves the units, so nobody else can issue them; shipping
/// sends the reserved units out; cancelling releases them.
/// Rules:
/// <list type="number">
/// <item>An order has between 1 and <see cref="MaxLines"/> lines, and each SKU appears on at most one line.</item>
/// <item>Each line orders a valid <see cref="Quantity"/>: between 1 and <see cref="Quantity.Max"/> units.</item>
/// <item>Placing an order reserves every line on its stock item, or none: only available stock can be reserved, and not while the SKU is counted. A SKU never stored has nothing available (409).</item>
/// <item>Only an open order can be shipped or cancelled.</item>
/// <item>Shipping takes every line's units off hand and out of reserved, or none: not while a SKU is counted, and only units still reserved.</item>
/// <item>Cancelling releases every line's units, or none; it is allowed while a SKU is counted.</item>
/// <item>An operation that breaks a rule changes neither the order nor any stock item.</item>
/// </list>
/// The order decides what happens to its stock items, so it calls them itself (see the domain-modeling skill, two aggregates):
/// it checks every line first and changes the stock items only when all checks pass.
/// </summary>
public sealed class SalesOrder
{
    /// <summary>The largest number of lines one order can have.</summary>
    public const int MaxLines = 50;

    private readonly List<SalesOrderLine> lines;

    public SalesOrderId Id { get; }

    public Customer Customer { get; }

    public SalesOrderStatus Status { get; private set; }

    /// <summary>The lines in the order they were placed.</summary>
    public IReadOnlyList<SalesOrderLine> Lines => lines;

    /// <summary>Units ordered over all lines.</summary>
    public int Units => lines.Sum(l => l.Quantity.Value);

    private SalesOrder(SalesOrderId id, Customer customer, SalesOrderStatus status, List<SalesOrderLine> lines)
    {
        Id = id;
        Customer = customer;
        Status = status;
        this.lines = lines;
    }

    /// <summary>
    /// Places a new open order and reserves each line on its stock item in <paramref name="stock"/> (one item per SKU on the order;
    /// pass <see cref="StockItem.Create"/> for a SKU never stored). The line rules are checked before any stock rule.
    /// </summary>
    public static SalesOrder Place(
        SalesOrderId id, Customer customer, IReadOnlyList<(Sku Sku, Quantity Quantity)> orderLines, IReadOnlyDictionary<Sku, StockItem> stock)
    {
        CheckLines(orderLines.Select(l => l.Sku).ToList());
        var order = new SalesOrder(id, customer, SalesOrderStatus.Open, orderLines.Select(l => new SalesOrderLine(l.Sku, l.Quantity)).ToList());
        order.ForEachLine(stock, (item, quantity) => item.CheckReserve(quantity), (item, quantity) => item.Reserve(quantity));
        return order;
    }

    /// <summary>Rebuilds an order from storage. The same line rules apply.</summary>
    public static SalesOrder Restore(
        SalesOrderId id, Customer customer, SalesOrderStatus status, IReadOnlyList<(Sku Sku, int Quantity)> storedLines)
    {
        if (!Enum.IsDefined(status))
        {
            throw new DomainException($"Sales order {id} has an unknown status ({(int)status}).");
        }

        CheckLines(storedLines.Select(l => l.Sku).ToList());
        return new SalesOrder(id, customer, status, storedLines.Select(l => new SalesOrderLine(l.Sku, Quantity.From(l.Quantity))).ToList());
    }

    /// <summary>The reserved units of every line leave the warehouse. The order becomes shipped.</summary>
    public void Ship(IReadOnlyDictionary<Sku, StockItem> stock)
    {
        EnsureOpen("ship");
        ForEachLine(stock, (item, quantity) => item.CheckShip(quantity), (item, quantity) => item.Ship(quantity));
        Status = SalesOrderStatus.Shipped;
    }

    /// <summary>The customer cancels: the reserved units of every line are released. The order becomes cancelled.</summary>
    public void Cancel(IReadOnlyDictionary<Sku, StockItem> stock)
    {
        EnsureOpen("cancel");
        ForEachLine(stock, (item, quantity) => item.CheckRelease(quantity), (item, quantity) => item.Release(quantity));
        Status = SalesOrderStatus.Cancelled;
    }

    /// <summary>Checks every line, then changes every line: a failed check leaves every stock item unchanged.</summary>
    private void ForEachLine(IReadOnlyDictionary<Sku, StockItem> stock, Action<StockItem, Quantity> check, Action<StockItem, Quantity> change)
    {
        var items = lines.Select(l => (Item: ItemOf(stock, l.Sku), l.Quantity)).ToList();
        items.ForEach(i => check(i.Item, i.Quantity));
        items.ForEach(i => change(i.Item, i.Quantity));
    }

    private static StockItem ItemOf(IReadOnlyDictionary<Sku, StockItem> stock, Sku sku) =>
        stock.TryGetValue(sku, out var item) && item.Sku == sku
            ? item
            : throw new ArgumentException($"The stock item of {sku} is missing.", nameof(stock));

    private void EnsureOpen(string action)
    {
        if (Status != SalesOrderStatus.Open)
        {
            throw new SalesOrderNotOpenException(Id, action, Status);
        }
    }

    private static void CheckLines(List<Sku> skus)
    {
        if (skus.Count is 0 or > MaxLines)
        {
            throw new DomainException($"A sales order must have 1 to {MaxLines} lines (was {skus.Count}).");
        }

        var duplicate = skus.GroupBy(s => s).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new DomainException($"SKU {duplicate.Key} appears on more than one line.");
        }
    }
}
