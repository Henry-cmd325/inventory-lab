using CsCheck;
using Inventory.Domain.Selling;
using Inventory.Domain.Stock;

namespace Inventory.Domain.Tests;

public class SalesOrderProperties
{
    private static readonly SalesOrderId AnyId = SalesOrderId.From(Guid.Parse("7c1d2e3f-4a5b-4c6d-8e7f-9a0b1c2d3e4f"));
    private static readonly Customer AnyCustomer = Customer.Parse("Corner Shop");

    /// <summary>The SKUs the model-based property trades in.</summary>
    private static readonly Sku[] Pool = new[] { "A-1", "B-2", "C-3" }.Select(Sku.Parse).ToArray();

    private enum Op { Place, Ship, Cancel, Receive, Release, StartCount, CancelCount }

    /// <summary>State-dependent edges: exactly what is available or reserved, and one more (see property-testing, "Edges that depend on the state").</summary>
    private enum Pick { Random, Available, OneMoreThanAvailable, Reserved, OneMoreThanReserved }

    private static readonly Gen<(Op Op, int Target, Pick Pick, int Random)> Step = Gen.Select(
        Gen.Frequency((4, Gen.Const(Op.Place)), (2, Gen.Const(Op.Ship)), (2, Gen.Const(Op.Cancel)), (2, Gen.Const(Op.Receive)),
                      (1, Gen.Const(Op.Release)), (1, Gen.Const(Op.StartCount)), (1, Gen.Const(Op.CancelCount))),
        Gen.Int[0, 20], Gen.Enum<Pick>(), Gen.Int[-1, 12]);

    /// <summary>The obviously correct model of one stock item: two numbers and a flag.</summary>
    private sealed class StockState(int onHand, int reserved)
    {
        public int OnHand = onHand;
        public int Reserved = reserved;
        public bool Counting;
        public int Available => OnHand - Reserved;
    }

    private static int Resolve(Pick pick, int random, StockState s) => pick switch
    {
        Pick.Available => s.Available,
        Pick.OneMoreThanAvailable => s.Available + 1,
        Pick.Reserved => s.Reserved,
        Pick.OneMoreThanReserved => s.Reserved + 1,
        _ => random,
    };

    [Fact]
    public void Orders_reserve_ship_and_release_stock_like_a_simple_model() =>
        Gen.Select(Gen.Int[0, 12].Array[Pool.Length], Gen.Int[0, 100].Array[Pool.Length], Step.Array[0, 40]).Sample((onHand, reservedPercent, steps) =>
        {
            var items = Pool.Select((sku, i) => StockItem.Restore(sku, onHand[i], onHand[i] * reservedPercent[i] / 100)).ToArray();
            var stock = Pool.Zip(items).ToDictionary(p => p.First, p => p.Second);
            var model = items.Select(i => new StockState(i.OnHand, i.Reserved)).ToArray();
            var orders = new List<(SalesOrder Order, int[] Skus, int[] Quantities, SalesOrderStatus Status)>();

            foreach (var (op, target, pick, random) in steps)
            {
                var sku = target % Pool.Length;
                switch (op)
                {
                    case Op.Place:
                    {
                        var lineSkus = Enumerable.Range(0, Pool.Length).Where(i => ((target % 7 + 1) & (1 << i)) != 0).ToArray();
                        var quantities = lineSkus.Select((s, n) => Resolve(pick, random + n, model[s])).ToArray();
                        if (quantities.Any(q => q < 1))
                        {
                            Assert.Throws<DomainException>(() => quantities.Select(Quantity.From).ToList());
                            break;
                        }

                        var lines = lineSkus.Select((s, n) => (Pool[s], Quantity.From(quantities[n]))).ToList();
                        var failing = lineSkus.Select((s, n) => (s, q: quantities[n])).FirstOrDefault(l => model[l.s].Counting || l.q > model[l.s].Available, (s: -1, q: 0));
                        if (failing.s < 0)
                        {
                            var order = SalesOrder.Place(AnyId, AnyCustomer, lines, stock);
                            Assert.Equal(SalesOrderStatus.Open, order.Status);
                            Assert.Equal(quantities.Sum(), order.Units);
                            Assert.Equal(lines, order.Lines.Select(l => (l.Sku, l.Quantity)).ToList());
                            for (var n = 0; n < lineSkus.Length; n++) model[lineSkus[n]].Reserved += quantities[n];
                            orders.Add((order, lineSkus, quantities, SalesOrderStatus.Open));
                        }
                        else
                        {
                            var ex = Assert.ThrowsAny<DomainException>(() => SalesOrder.Place(AnyId, AnyCustomer, lines, stock));
                            var f = model[failing.s];
                            Assert.Equal(
                                f.Counting ? $"Cannot reserve {Pool[failing.s]}: it is being counted. Post or cancel the count first."
                                : f.Reserved == 0 ? $"Cannot reserve {failing.q} of {Pool[failing.s]}: only {f.OnHand} on hand."
                                : $"Cannot reserve {failing.q} of {Pool[failing.s]}: only {f.Available} available ({f.OnHand} on hand, {f.Reserved} reserved).",
                                ex.Message);
                            Assert.IsType(f.Counting ? typeof(StockBeingCountedException) : typeof(InsufficientStockException), ex);
                        }

                        break;
                    }

                    case Op.Ship or Op.Cancel when orders.Count > 0:
                    {
                        var index = target % orders.Count;
                        var (order, lineSkus, quantities, status) = orders[index];
                        var ship = op == Op.Ship;
                        var action = ship ? "ship" : "cancel";
                        if (status != SalesOrderStatus.Open)
                        {
                            var ex = Assert.Throws<SalesOrderNotOpenException>(() => Run(order, ship, stock));
                            Assert.Equal($"Cannot {action} sales order {AnyId}: it is {status.ToString().ToLowerInvariant()}.", ex.Message);
                            break;
                        }

                        var failing = lineSkus.Select((s, n) => (s, q: quantities[n]))
                            .FirstOrDefault(l => (ship && model[l.s].Counting) || l.q > model[l.s].Reserved, (s: -1, q: 0));
                        if (failing.s < 0)
                        {
                            Run(order, ship, stock);
                            for (var n = 0; n < lineSkus.Length; n++)
                            {
                                model[lineSkus[n]].Reserved -= quantities[n];
                                if (ship) model[lineSkus[n]].OnHand -= quantities[n];
                            }

                            orders[index] = (order, lineSkus, quantities, ship ? SalesOrderStatus.Shipped : SalesOrderStatus.Cancelled);
                        }
                        else
                        {
                            var ex = Assert.ThrowsAny<DomainException>(() => Run(order, ship, stock));
                            var f = model[failing.s];
                            Assert.Equal(
                                ship && f.Counting ? $"Cannot ship {Pool[failing.s]}: it is being counted. Post or cancel the count first."
                                : $"Cannot {(ship ? "ship" : "release")} {failing.q} of {Pool[failing.s]}: only {f.Reserved} reserved.",
                                ex.Message);
                        }

                        break;
                    }

                    case Op.Receive when random >= 1 && !model[sku].Counting:
                        items[sku].Receive(Quantity.From(random));
                        model[sku].OnHand += random;
                        break;
                    case Op.Release:
                        // Someone releases units through the stock endpoints: an open order's units may no longer be reserved.
                        var release = Resolve(pick, random, model[sku]);
                        if (release >= 1 && release <= model[sku].Reserved)
                        {
                            items[sku].Release(Quantity.From(release));
                            model[sku].Reserved -= release;
                        }

                        break;
                    case Op.StartCount when !model[sku].Counting:
                        items[sku].StartCount();
                        model[sku].Counting = true;
                        break;
                    case Op.CancelCount when model[sku].Counting:
                        items[sku].CancelCount();
                        model[sku].Counting = false;
                        break;
                }

                for (var i = 0; i < Pool.Length; i++)
                {
                    Assert.Equal(model[i].OnHand, items[i].OnHand);
                    Assert.Equal(model[i].Reserved, items[i].Reserved);
                    Assert.Equal(model[i].Counting, items[i].BeingCounted);
                }

                Assert.All(orders, o => Assert.Equal(o.Status, o.Order.Status));
            }
        });

    private static void Run(SalesOrder order, bool ship, IReadOnlyDictionary<Sku, StockItem> stock)
    {
        if (ship) order.Ship(stock);
        else order.Cancel(stock);
    }

    [Fact]
    public void A_line_that_cannot_be_reserved_leaves_every_stock_item_unchanged()
    {
        var (a, b) = (StockItem.Restore(Pool[0], 10), StockItem.Restore(Pool[1], 2));
        var stock = new Dictionary<Sku, StockItem> { [a.Sku] = a, [b.Sku] = b };
        Assert.Throws<InsufficientStockException>(() =>
            SalesOrder.Place(AnyId, AnyCustomer, [(a.Sku, Quantity.From(5)), (b.Sku, Quantity.From(3))], stock));
        Assert.Equal((10, 0, 2, 0), (a.OnHand, a.Reserved, b.OnHand, b.Reserved));
    }

    [Fact]
    public void A_line_that_cannot_ship_leaves_the_order_and_every_stock_item_unchanged()
    {
        var (a, b) = (StockItem.Restore(Pool[0], 10), StockItem.Restore(Pool[1], 5));
        var stock = new Dictionary<Sku, StockItem> { [a.Sku] = a, [b.Sku] = b };
        var order = SalesOrder.Place(AnyId, AnyCustomer, [(a.Sku, Quantity.From(4)), (b.Sku, Quantity.From(5))], stock);
        b.StartCount();
        Assert.Throws<StockBeingCountedException>(() => order.Ship(stock));
        Assert.Equal((SalesOrderStatus.Open, 10, 4, 5, 5), (order.Status, a.OnHand, a.Reserved, b.OnHand, b.Reserved));

        b.CancelCount();
        order.Ship(stock);
        Assert.Equal((SalesOrderStatus.Shipped, 6, 0, 0, 0), (order.Status, a.OnHand, a.Reserved, b.OnHand, b.Reserved));
    }

    [Fact]
    public void Cancelling_is_allowed_while_a_sku_is_counted()
    {
        var a = StockItem.Restore(Pool[0], 3);
        var stock = new Dictionary<Sku, StockItem> { [a.Sku] = a };
        var order = SalesOrder.Place(AnyId, AnyCustomer, [(a.Sku, Quantity.From(3))], stock);
        a.StartCount();
        order.Cancel(stock);
        Assert.Equal((SalesOrderStatus.Cancelled, 3, 0), (order.Status, a.OnHand, a.Reserved));
    }

    [Fact]
    public void A_sku_never_stored_has_nothing_to_reserve()
    {
        var sku = Pool[2];
        var stock = new Dictionary<Sku, StockItem> { [sku] = StockItem.Create(sku) };
        var ex = Assert.Throws<InsufficientStockException>(() => SalesOrder.Place(AnyId, AnyCustomer, [(sku, Quantity.From(1))], stock));
        Assert.Equal("Cannot reserve 1 of C-3: only 0 on hand.", ex.Message);
    }

    [Fact]
    public void An_order_has_1_to_50_lines_and_each_sku_once() =>
        Gen.OneOf(Gen.Int[0, 60], Gen.Int[0, 1], Gen.Int[SalesOrder.MaxLines - 1, SalesOrder.MaxLines + 1]).Sample(count =>
        {
            var lines = Enumerable.Range(0, count).Select(i => (Sku.Parse($"S-{i}"), Quantity.From(1))).ToList();
            var stock = lines.ToDictionary(l => l.Item1, l => StockItem.Restore(l.Item1, 1));
            if (count is >= 1 and <= SalesOrder.MaxLines)
            {
                Assert.Equal(count, SalesOrder.Place(AnyId, AnyCustomer, lines, stock).Lines.Count);
                Assert.Equal(count, SalesOrder.Restore(AnyId, AnyCustomer, SalesOrderStatus.Open, lines.Select(l => (l.Item1, 1)).ToList()).Lines.Count);
            }
            else
            {
                var ex = Assert.Throws<DomainException>(() => SalesOrder.Place(AnyId, AnyCustomer, lines, stock));
                Assert.Equal($"A sales order must have 1 to 50 lines (was {count}).", ex.Message);
                Assert.Throws<DomainException>(() => SalesOrder.Restore(AnyId, AnyCustomer, SalesOrderStatus.Open, lines.Select(l => (l.Item1, 1)).ToList()));
            }
        });

    [Fact]
    public void A_sku_on_two_lines_is_rejected_before_any_stock_rule()
    {
        var sku = Pool[0];
        var counted = StockItem.Restore(sku, 0);
        counted.StartCount();
        var ex = Assert.Throws<DomainException>(() =>
            SalesOrder.Place(AnyId, AnyCustomer, [(sku, Quantity.From(1)), (sku, Quantity.From(2))], new Dictionary<Sku, StockItem> { [sku] = counted }));
        Assert.Equal("SKU A-1 appears on more than one line.", ex.Message);
        Assert.Throws<DomainException>(() => SalesOrder.Restore(AnyId, AnyCustomer, SalesOrderStatus.Open, [(sku, 1), (sku, 2)]));
    }

    [Fact]
    public void A_missing_stock_item_is_a_programming_error()
    {
        var other = StockItem.Restore(Pool[1], 5);
        var ex = Assert.Throws<ArgumentException>(() =>
            SalesOrder.Place(AnyId, AnyCustomer, [(Pool[0], Quantity.From(1))], new Dictionary<Sku, StockItem> { [Pool[0]] = other }));
        Assert.StartsWith("The stock item of A-1 is missing.", ex.Message);
        Assert.Throws<ArgumentException>(() => SalesOrder.Place(AnyId, AnyCustomer, [(Pool[0], Quantity.From(1))], new Dictionary<Sku, StockItem>()));
        Assert.Equal(0, other.Reserved);
    }

    [Fact]
    public void Restore_keeps_every_value_and_checks_the_rules() =>
        Gen.Select(Gen.Enum<SalesOrderStatus>(), Gen.Int[1, 1000], Gen.Int[1, 1000]).Sample((status, q1, q2) =>
        {
            var order = SalesOrder.Restore(AnyId, AnyCustomer, status, [(Pool[0], q1), (Pool[1], q2)]);
            Assert.Equal((AnyId, AnyCustomer, status, q1 + q2), (order.Id, order.Customer, order.Status, order.Units));
            Assert.Equal([new SalesOrderLine(Pool[0], Quantity.From(q1)), new SalesOrderLine(Pool[1], Quantity.From(q2))], order.Lines);
        });

    [Fact]
    public void Restore_rejects_an_unknown_status_or_a_bad_quantity()
    {
        var ex = Assert.Throws<DomainException>(() => SalesOrder.Restore(AnyId, AnyCustomer, (SalesOrderStatus)7, [(Pool[0], 1)]));
        Assert.Equal($"Sales order {AnyId} has an unknown status (7).", ex.Message);
        Assert.Throws<DomainException>(() => SalesOrder.Restore(AnyId, AnyCustomer, SalesOrderStatus.Open, [(Pool[0], 0)]));
    }
}
