using CsCheck;
using Inventory.Domain;
using Inventory.Domain.Purchasing;
using Inventory.Domain.Stock;

namespace Inventory.Domain.Tests;

public class PurchaseOrderProperties
{
    private static readonly PurchaseOrderId AnyId = PurchaseOrderId.From(Guid.Parse("11111111-2222-3333-4444-555555555555"));
    private static readonly Supplier AnySupplier = Supplier.Parse("Acme Supplies");

    /// <summary>SKUs the generators pick from; the order uses a subset, so some receipts name a SKU that is not on it.</summary>
    private static readonly Sku[] Pool = new[] { "A-1", "B-2", "C-3", "D-4", "E-5", "F-6" }.Select(Sku.Parse).ToArray();

    /// <summary>1 to 4 distinct SKUs from the pool, each with 1 to 10 units ordered.</summary>
    private static readonly Gen<(Sku Sku, int Ordered)[]> OrderLines =
        Gen.Shuffle(Pool, 1, 4).SelectMany(skus => Gen.Int[1, 10].Array[skus.Length].Select(qty => skus.Zip(qty).ToArray()));

    private enum Op { Receive, Cancel }

    private static readonly Gen<(Op Op, int SkuIndex, int Quantity)> Operation =
        Gen.Select(Gen.Frequency((6, Gen.Const(Op.Receive)), (1, Gen.Const(Op.Cancel))), Gen.Int[0, Pool.Length - 1], Gen.Int[-1, 12]);

    private static PurchaseOrder NewOrder((Sku Sku, int Ordered)[] lines) =>
        PurchaseOrder.Create(AnyId, AnySupplier, lines.Select(l => (l.Sku, Quantity.From(l.Ordered))).ToList());

    private static (PurchaseOrderStatus, (Sku, int, int)[]) Snapshot(PurchaseOrder order) =>
        (order.Status, order.Lines.Select(l => (l.Sku, l.Ordered, l.Received)).ToArray());

    [Fact]
    public void Receipts_and_cancellation_match_a_simple_model() =>
        Gen.Select(OrderLines, Operation.Array[0, 40]).Sample((lines, ops) =>
        {
            var order = NewOrder(lines);
            var received = lines.ToDictionary(l => l.Sku, _ => 0);
            var ordered = lines.ToDictionary(l => l.Sku, l => l.Ordered);
            var status = PurchaseOrderStatus.Open;

            foreach (var (op, skuIndex, qty) in ops)
            {
                var sku = Pool[skuIndex];
                if (op == Op.Cancel)
                {
                    if (status == PurchaseOrderStatus.Open)
                    {
                        order.Cancel();
                        status = PurchaseOrderStatus.Cancelled;
                    }
                    else
                    {
                        var ex = Assert.Throws<PurchaseOrderNotOpenException>(order.Cancel);
                        Assert.Equal($"Cannot cancel purchase order {AnyId}: it is {status.ToString().ToLowerInvariant()}.", ex.Message);
                    }
                }
                else if (qty is >= 1 and <= Quantity.Max)
                {
                    var quantity = Quantity.From(qty);
                    if (!ordered.ContainsKey(sku))
                    {
                        var ex = Assert.Throws<DomainException>(() => order.Receive(sku, quantity));
                        Assert.Equal($"Purchase order {AnyId} has no line for {sku}.", ex.Message);
                    }
                    else if (status != PurchaseOrderStatus.Open)
                    {
                        var ex = Assert.Throws<PurchaseOrderNotOpenException>(() => order.Receive(sku, quantity));
                        Assert.Equal($"Cannot receive goods on purchase order {AnyId}: it is {status.ToString().ToLowerInvariant()}.", ex.Message);
                    }
                    else if (qty > ordered[sku] - received[sku])
                    {
                        var ex = Assert.Throws<OverReceiptException>(() => order.Receive(sku, quantity));
                        Assert.Equal($"Cannot receive {qty} of {sku} on purchase order {AnyId}: only {ordered[sku] - received[sku]} outstanding.", ex.Message);
                    }
                    else
                    {
                        order.Receive(sku, quantity);
                        received[sku] += qty;
                        if (received.All(r => r.Value == ordered[r.Key]))
                        {
                            status = PurchaseOrderStatus.Received;
                        }
                    }
                }

                Assert.Equal(status, order.Status);
                Assert.Equal(lines.Select(l => (l.Sku, l.Ordered, received[l.Sku])), order.Lines.Select(l => (l.Sku, l.Ordered, l.Received)));
                Assert.All(order.Lines, l => Assert.InRange(l.Received, 0, l.Ordered));
                Assert.Equal(received.Values.Sum(), order.ReceivedUnits);
                Assert.Equal(ordered.Values.Sum(), order.OrderedUnits);
                Assert.All(order.Lines, l => Assert.Equal(l.Ordered - l.Received, l.Outstanding));
            }
        });

    [Fact]
    public void A_failed_receipt_or_cancellation_changes_nothing() =>
        Gen.Select(OrderLines, Operation.Array[0, 30], Operation).Sample((lines, setup, last) =>
        {
            var order = NewOrder(lines);
            foreach (var op in setup)
            {
                TryApply(order, op);
            }

            var before = Snapshot(order);
            if (!TryApply(order, last))
            {
                var after = Snapshot(order);
                Assert.Equal(before.Item1, after.Item1);
                Assert.Equal(before.Item2, after.Item2);
            }
        });

    [Fact]
    public void A_new_order_is_open_with_nothing_received() =>
        OrderLines.Sample(lines =>
        {
            var order = NewOrder(lines);
            Assert.Equal(PurchaseOrderStatus.Open, order.Status);
            Assert.Equal(AnyId, order.Id);
            Assert.Equal(AnySupplier, order.Supplier);
            Assert.All(order.Lines, l => Assert.Equal(0, l.Received));
            Assert.Equal(lines.Select(l => (l.Sku, l.Ordered)), order.Lines.Select(l => (l.Sku, l.Ordered)));
        });

    [Fact]
    public void Receiving_every_outstanding_unit_makes_the_order_received() =>
        OrderLines.Sample(lines =>
        {
            var order = NewOrder(lines);
            for (var i = 0; i < lines.Length; i++)
            {
                Assert.Equal(PurchaseOrderStatus.Open, order.Status);
                order.Receive(lines[i].Sku, Quantity.From(lines[i].Ordered));
            }

            Assert.Equal(PurchaseOrderStatus.Received, order.Status);
            Assert.Equal(order.OrderedUnits, order.ReceivedUnits);
        });

    [Fact]
    public void An_order_needs_1_to_50_lines() =>
        Gen.Int[0, PurchaseOrder.MaxLines + 3].Sample(count =>
        {
            var lines = Enumerable.Range(0, count).Select(i => (Sku.Parse($"L-{i}"), Quantity.From(1))).ToList();
            if (count is >= 1 and <= PurchaseOrder.MaxLines)
            {
                Assert.Equal(count, PurchaseOrder.Create(AnyId, AnySupplier, lines).Lines.Count);
            }
            else
            {
                var ex = Assert.Throws<DomainException>(() => PurchaseOrder.Create(AnyId, AnySupplier, lines));
                Assert.Equal($"A purchase order must have 1 to 50 lines (was {count}).", ex.Message);
            }
        });

    /// <summary>
    /// The random count above hits exactly 50 only about 85% of the time, so Stryker once saw "> MaxLines" mutated to
    /// ">= MaxLines" survive (inventory run 6). The edges are checked here on every run.
    /// </summary>
    [Theory]
    [InlineData(PurchaseOrder.MaxLines, true)]
    [InlineData(PurchaseOrder.MaxLines + 1, false)]
    public void The_line_limit_is_exactly_50(int count, bool accepted)
    {
        var lines = Enumerable.Range(0, count).Select(i => (Sku.Parse($"L-{i}"), Quantity.From(1))).ToList();
        if (accepted) Assert.Equal(count, PurchaseOrder.Create(AnyId, AnySupplier, lines).Lines.Count);
        else Assert.Throws<DomainException>(() => PurchaseOrder.Create(AnyId, AnySupplier, lines));
    }

    [Fact]
    public void A_sku_appears_on_at_most_one_line() =>
        OrderLines.Sample(lines =>
        {
            var withDuplicate = lines.Select(l => (l.Sku, Quantity.From(l.Ordered))).Append((lines[^1].Sku, Quantity.From(1))).ToList();
            var ex = Assert.Throws<DomainException>(() => PurchaseOrder.Create(AnyId, AnySupplier, withDuplicate));
            Assert.Equal($"SKU {lines[^1].Sku} appears on more than one line.", ex.Message);
        });

    [Fact]
    public void Restore_round_trips_any_reachable_order() =>
        Gen.Select(OrderLines, Operation.Array[0, 30]).Sample((lines, ops) =>
        {
            var order = NewOrder(lines);
            foreach (var op in ops)
            {
                TryApply(order, op);
            }

            var restored = PurchaseOrder.Restore(order.Id, order.Supplier, order.Status,
                order.Lines.Select(l => (l.Sku, l.Ordered, l.Received)).ToList());
            Assert.Equal(Snapshot(order).Item1, Snapshot(restored).Item1);
            Assert.Equal(Snapshot(order).Item2, Snapshot(restored).Item2);
        });

    [Fact]
    public void Restore_rejects_received_outside_0_to_ordered() =>
        Gen.Select(Gen.Int[1, 10], Gen.Bool, Gen.Int[1, 5]).Sample((ordered, below, by) =>
        {
            var bad = below ? -by : ordered + by;
            var ex = Assert.Throws<DomainException>(() =>
                PurchaseOrder.Restore(AnyId, AnySupplier, PurchaseOrderStatus.Cancelled, [(Pool[0], ordered, bad)]));
            Assert.Equal($"Received units of {Pool[0]} on purchase order {AnyId} must be between 0 and {ordered} (was {bad}).", ex.Message);
        });

    [Fact]
    public void Restore_rejects_a_status_that_does_not_match_the_lines()
    {
        var full = new List<(Sku, int, int)> { (Pool[0], 5, 5) };
        var partial = new List<(Sku, int, int)> { (Pool[0], 5, 4) };

        var open = Assert.Throws<DomainException>(() => PurchaseOrder.Restore(AnyId, AnySupplier, PurchaseOrderStatus.Open, full));
        Assert.Equal($"Purchase order {AnyId} cannot be open when every line is received in full.", open.Message);
        var received = Assert.Throws<DomainException>(() => PurchaseOrder.Restore(AnyId, AnySupplier, PurchaseOrderStatus.Received, partial));
        Assert.Equal($"Purchase order {AnyId} cannot be received when not every line is received in full.", received.Message);
        var unknown = Assert.Throws<DomainException>(() => PurchaseOrder.Restore(AnyId, AnySupplier, (PurchaseOrderStatus)7, partial));
        Assert.Equal($"Purchase order {AnyId} has an unknown status (7).", unknown.Message);

        Assert.Equal(PurchaseOrderStatus.Cancelled, PurchaseOrder.Restore(AnyId, AnySupplier, PurchaseOrderStatus.Cancelled, full).Status);
        Assert.Equal(PurchaseOrderStatus.Cancelled, PurchaseOrder.Restore(AnyId, AnySupplier, PurchaseOrderStatus.Cancelled, partial).Status);
    }

    [Fact]
    public void Restore_applies_the_line_rules()
    {
        Assert.Throws<DomainException>(() => PurchaseOrder.Restore(AnyId, AnySupplier, PurchaseOrderStatus.Open, []));
        // Cancelled, so only the quantity rule can reject these lines.
        foreach (var ordered in new[] { 0, Quantity.Max + 1 })
        {
            var ex = Assert.Throws<DomainException>(() => PurchaseOrder.Restore(AnyId, AnySupplier, PurchaseOrderStatus.Cancelled, [(Pool[0], ordered, 0)]));
            Assert.Equal($"Quantity must be between 1 and {Quantity.Max} (was {ordered}).", ex.Message);
        }

        Assert.Equal(Quantity.Max, PurchaseOrder.Restore(AnyId, AnySupplier, PurchaseOrderStatus.Cancelled, [(Pool[0], Quantity.Max, 0)]).OrderedUnits);
        Assert.Throws<DomainException>(() => PurchaseOrder.Restore(AnyId, AnySupplier, PurchaseOrderStatus.Open, [(Pool[0], 3, 0), (Pool[0], 2, 0)]));
    }

    private static bool TryApply(PurchaseOrder order, (Op Op, int SkuIndex, int Quantity) op)
    {
        try
        {
            if (op.Op == Op.Cancel) order.Cancel();
            else order.Receive(Pool[op.SkuIndex], Quantity.From(op.Quantity));
            return true;
        }
        catch (DomainException)
        {
            return false;
        }
    }
}
