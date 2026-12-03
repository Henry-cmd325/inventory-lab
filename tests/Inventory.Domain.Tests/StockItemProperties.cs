using CsCheck;
using Inventory.Domain;
using Inventory.Domain.Adjusting;
using Inventory.Domain.Selling;
using Inventory.Domain.Stock;

namespace Inventory.Domain.Tests;

public class StockItemProperties
{
    private static readonly Sku AnySku = Sku.Parse("SKU-1");
    private static readonly SalesOrderId OrderId = SalesOrderId.From(Guid.Parse("0d1e2f3a-4b5c-4d6e-8f70-8192a3b4c5d6"));
    private static readonly StockAdjustmentId AdjustmentId = StockAdjustmentId.From(Guid.Parse("5b9e2a1c-3d4f-4e6a-8b7c-9d0e1f2a3b4c"));

    /// <summary>Quantities around every boundary: invalid, small, around MaxMovement.</summary>
    private static readonly Gen<int> Quantities = Gen.OneOf(
        Gen.Int[-3, 0],
        Gen.Int[1, 50],
        Gen.Int[Quantity.Max - 2, Quantity.Max + 2],
        Gen.Const(int.MinValue),
        Gen.Const(int.MaxValue));

    private enum Op { Receive, Issue }

    private static readonly Gen<(Op Op, int Quantity)> Operation = Gen.Select(Gen.Enum<Op>(), Quantities);

    [Fact]
    public void On_hand_never_goes_negative_and_matches_a_simple_model() =>
        Gen.Select(Gen.Int[0, 100], Operation.Array[0, 80]).Sample((start, ops) =>
        {
            var item = StockItem.Restore(AnySku, start);
            long model = start;

            foreach (var (op, quantity) in ops)
            {
                var validMovement = quantity is >= 1 and <= Quantity.Max;
                var expectedOk = op == Op.Receive
                    ? validMovement && model + quantity <= StockItem.MaxOnHand
                    : validMovement && quantity <= model;

                if (expectedOk)
                {
                    Apply(item, op, quantity);
                    model += op == Op.Receive ? quantity : -quantity;
                }
                else
                {
                    Assert.ThrowsAny<DomainException>(() => Apply(item, op, quantity));
                }

                Assert.True(item.OnHand >= 0);
                Assert.Equal(model, item.OnHand);
            }
        });

    [Fact]
    public void A_rejected_movement_changes_nothing() =>
        Gen.Select(Gen.Int[0, 1000], Operation).Sample((start, move) =>
        {
            var item = StockItem.Restore(AnySku, start);
            try
            {
                Apply(item, move.Op, move.Quantity);
            }
            catch (DomainException)
            {
                Assert.Equal(start, item.OnHand);
            }
        });

    [Fact]
    public void Issuing_more_than_on_hand_fails_with_insufficient_stock() =>
        Gen.Select(Gen.Int[0, 1000], Gen.Int[1, 1000]).Where((onHand, extra) => onHand + extra <= Quantity.Max)
            .Sample((onHand, extra) =>
            {
                var item = StockItem.Restore(AnySku, onHand);
                var error = Assert.Throws<InsufficientStockException>(() => item.Issue(Quantity.From(onHand + extra)));
                Assert.Equal(onHand + extra, error.Requested);
                Assert.Equal(onHand, error.OnHand);
                Assert.Equal(AnySku, error.Sku);
                Assert.Equal($"Cannot issue {onHand + extra} of SKU-1: only {onHand} on hand.", error.Message);
            });

    [Fact]
    public void Issuing_everything_on_hand_leaves_zero() =>
        Gen.Int[1, Quantity.Max].Sample(onHand =>
        {
            var item = StockItem.Restore(AnySku, onHand);
            item.Issue(Quantity.From(onHand));
            Assert.Equal(0, item.OnHand);
        });

    [Fact]
    public void Receiving_then_issuing_the_same_quantity_returns_to_the_start() =>
        Gen.Select(Gen.Int[0, 10_000], Gen.Int[1, Quantity.Max]).Sample((start, quantity) =>
        {
            var item = StockItem.Restore(AnySku, start);
            item.Receive(Quantity.From(quantity));
            Assert.Equal(start + quantity, item.OnHand);
            item.Issue(Quantity.From(quantity));
            Assert.Equal(start, item.OnHand);
        });

    [Fact]
    public void Receiving_up_to_the_maximum_on_hand_is_allowed_and_one_more_is_not() =>
        Gen.Int[1, Quantity.Max].Sample(quantity =>
        {
            var full = StockItem.Restore(AnySku, StockItem.MaxOnHand - quantity);
            full.Receive(Quantity.From(quantity));
            Assert.Equal(StockItem.MaxOnHand, full.OnHand);

            var almost = StockItem.Restore(AnySku, StockItem.MaxOnHand - quantity + 1);
            var error = Assert.Throws<OnHandLimitExceededException>(() => almost.Receive(Quantity.From(quantity)));
            Assert.Equal($"Cannot add {quantity} to SKU-1: on hand would exceed the maximum of {StockItem.MaxOnHand} ({StockItem.MaxOnHand - quantity + 1} on hand).", error.Message);
            Assert.Equal(StockItem.MaxOnHand - quantity + 1, almost.OnHand);
        });

    [Fact]
    public void One_movement_alone_can_never_pass_the_maximum_on_hand() =>
        Assert.True(Quantity.Max <= StockItem.MaxOnHand, "A quantity above MaxOnHand would be wrong on its own (400), not because of the stock (409).");

    [Fact]
    public void Restore_rejects_negative_on_hand_and_keeps_valid_values() =>
        Gen.Int.Sample(onHand =>
        {
            if (onHand < 0)
            {
                var error = Assert.Throws<DomainException>(() => StockItem.Restore(AnySku, onHand));
                Assert.Contains($"(was {onHand})", error.Message, StringComparison.Ordinal);
            }
            else
            {
                var item = StockItem.Restore(AnySku, onHand);
                Assert.Equal(onHand, item.OnHand);
                Assert.Equal(AnySku, item.Sku);
            }
        });

    [Fact]
    public void A_new_item_starts_empty() =>
        Assert.Equal(0, StockItem.Create(AnySku).OnHand);

    [Theory]
    [InlineData(0)]
    [InlineData(Quantity.Max + 1)]
    public void Movement_limits_apply_to_receipts_and_issues(int quantity)
    {
        var item = StockItem.Restore(AnySku, Quantity.Max + 10);
        Assert.Throws<DomainException>(() => item.Receive(Quantity.From(quantity)));
        Assert.Throws<DomainException>(() => item.Issue(Quantity.From(quantity)));
    }

    [Fact]
    public void The_largest_movement_is_allowed()
    {
        var item = StockItem.Create(AnySku);
        item.Receive(Quantity.From(Quantity.Max));
        item.Issue(Quantity.From(Quantity.Max));
        Assert.Equal(0, item.OnHand);
    }

    private enum Move { Receive, Issue, Reserve, Release, StartCount, PostCount, CancelCount, WriteOff, AddFound, Ship }

    private static readonly Gen<(Move Move, int Quantity)> AnyMove = Gen.Select(Gen.Enum<Move>(), Quantities);

    [Fact]
    public void Reserved_stays_between_zero_and_on_hand_and_matches_a_simple_model() =>
        Gen.Select(Gen.Int[0, 100], Gen.Int[0, 100], AnyMove.Array[0, 80]).Where((onHand, reserved, _) => reserved <= onHand)
            .Sample((startOnHand, startReserved, moves) =>
            {
                var item = StockItem.Restore(AnySku, startOnHand, startReserved);
                long onHand = startOnHand, reserved = startReserved;
                var counting = false;

                foreach (var (move, quantity) in moves)
                {
                    var valid = quantity is >= 1 and <= Quantity.Max;
                    var available = onHand - reserved;
                    var expectedOk = move switch
                    {
                        Move.Receive => valid && !counting && onHand + quantity <= StockItem.MaxOnHand,
                        Move.Issue or Move.Reserve => valid && !counting && quantity <= available,
                        Move.Release => valid && quantity <= reserved,
                        Move.StartCount => !counting,
                        Move.PostCount => counting && quantity >= 0 && quantity >= reserved,
                        Move.WriteOff => valid && !counting && quantity <= available,
                        Move.AddFound => valid && !counting && onHand + quantity <= StockItem.MaxOnHand,
                        Move.Ship => valid && !counting && quantity <= reserved,
                        _ => counting,
                    };

                    if (expectedOk)
                    {
                        ApplyMove(item, move, quantity);
                        switch (move)
                        {
                            case Move.Receive: onHand += quantity; break;
                            case Move.Issue: onHand -= quantity; break;
                            case Move.Reserve: reserved += quantity; break;
                            case Move.Release: reserved -= quantity; break;
                            case Move.StartCount: counting = true; break;
                            case Move.PostCount: onHand = quantity; counting = false; break;
                            case Move.CancelCount: counting = false; break;
                            case Move.WriteOff: onHand -= quantity; break;
                            case Move.AddFound: onHand += quantity; break;
                            case Move.Ship: onHand -= quantity; reserved -= quantity; break;
                        }
                    }
                    else
                    {
                        Assert.ThrowsAny<DomainException>(() => ApplyMove(item, move, quantity));
                    }

                    Assert.InRange(item.Reserved, 0, item.OnHand);
                    Assert.Equal(onHand, item.OnHand);
                    Assert.Equal(reserved, item.Reserved);
                    Assert.Equal(onHand - reserved, item.Available);
                    Assert.Equal(counting, item.BeingCounted);
                }
            });

    [Fact]
    public void A_rejected_move_changes_neither_on_hand_nor_reserved() =>
        Gen.Select(Gen.Int[0, 1000], Gen.Int[0, 1000], AnyMove).Where((onHand, reserved, _) => reserved <= onHand)
            .Sample((onHand, reserved, move) =>
            {
                var item = StockItem.Restore(AnySku, onHand, reserved);
                try
                {
                    ApplyMove(item, move.Move, move.Quantity);
                }
                catch (DomainException)
                {
                    Assert.Equal(onHand, item.OnHand);
                    Assert.Equal(reserved, item.Reserved);
                }
            });

    [Fact]
    public void Reserved_units_cannot_be_issued_or_reserved_again() =>
        Gen.Select(Gen.Int[1, 1000], Gen.Int[0, 1000], Gen.Int[1, 1000])
            .Where((reserved, free, extra) => free + extra <= Quantity.Max)
            .Sample((reserved, free, extra) =>
            {
                var item = StockItem.Restore(AnySku, reserved + free, reserved);
                var requested = free + extra;
                var expected = $"only {free} available ({reserved + free} on hand, {reserved} reserved).";

                var issue = Assert.Throws<InsufficientStockException>(() => item.Issue(Quantity.From(requested)));
                Assert.Equal($"Cannot issue {requested} of SKU-1: {expected}", issue.Message);
                Assert.Equal(reserved, issue.Reserved);
                Assert.Equal(reserved + free, issue.OnHand);
                Assert.Equal(requested, issue.Requested);

                var reserve = Assert.Throws<InsufficientStockException>(() => item.Reserve(Quantity.From(requested)));
                Assert.Equal($"Cannot reserve {requested} of SKU-1: {expected}", reserve.Message);
                Assert.Equal(AnySku, reserve.Sku);
            });

    [Fact]
    public void Releasing_more_than_reserved_fails_with_reservation_exceeded() =>
        Gen.Select(Gen.Int[0, 1000], Gen.Int[1, 1000]).Sample((reserved, extra) =>
        {
            var item = StockItem.Restore(AnySku, reserved + 5, reserved);
            var error = Assert.Throws<ReservationExceededException>(() => item.Release(Quantity.From(reserved + extra)));
            Assert.Equal($"Cannot release {reserved + extra} of SKU-1: only {reserved} reserved.", error.Message);
            Assert.Equal(reserved + extra, error.Requested);
            Assert.Equal(reserved, error.Reserved);
            Assert.Equal(AnySku, error.Sku);
        });

    [Fact]
    public void Reserving_then_releasing_the_same_quantity_returns_to_the_start() =>
        Gen.Select(Gen.Int[0, 10_000], Gen.Int[1, Quantity.Max]).Sample((reserved, quantity) =>
        {
            var item = StockItem.Restore(AnySku, reserved + quantity, reserved);
            item.Reserve(Quantity.From(quantity));
            Assert.Equal(reserved + quantity, item.Reserved);
            Assert.Equal(0, item.Available);
            item.Release(Quantity.From(quantity));
            Assert.Equal(reserved, item.Reserved);
            Assert.Equal(quantity, item.Available);
        });

    [Fact]
    public void Everything_available_can_be_reserved_and_everything_reserved_released() =>
        AvailableAndReserved.Sample(CheckReserveAllReleaseAll);

    // On hand (available + reserved) stays within Quantity.Max, so "release everything reserved" is one valid movement.
    private static readonly Gen<(int Available, int Reserved)> AvailableAndReserved =
        Gen.Select(Gen.Int[1, Quantity.Max - 1000], Gen.Int[0, 1000]);

    private static void CheckReserveAllReleaseAll((int Available, int Reserved) input)
        {
            var (available, reserved) = input;
            var item = StockItem.Restore(AnySku, available + reserved, reserved);
            item.Reserve(Quantity.From(available));
            Assert.Equal(item.OnHand, item.Reserved);
            item.Release(Quantity.From(item.Reserved));
            Assert.Equal(0, item.Reserved);
        }

    [Fact]
    public void Restore_rejects_reserved_outside_zero_to_on_hand() =>
        Gen.Select(Gen.Int[0, 1000], Gen.Int).Sample((onHand, reserved) =>
        {
            if (reserved < 0 || reserved > onHand)
            {
                var error = Assert.Throws<DomainException>(() => StockItem.Restore(AnySku, onHand, reserved));
                Assert.Equal($"Reserved stock of SKU-1 must be between 0 and {onHand} on hand (was {reserved}).", error.Message);
            }
            else
            {
                var item = StockItem.Restore(AnySku, onHand, reserved);
                Assert.Equal(reserved, item.Reserved);
                Assert.Equal(onHand - reserved, item.Available);
            }
        });

    [Theory]
    [InlineData(5, 0)]
    [InlineData(5, 5)]
    [InlineData(0, 0)]
    public void Restore_accepts_the_edges_of_reserved(int onHand, int reserved) =>
        Assert.Equal(reserved, StockItem.Restore(AnySku, onHand, reserved).Reserved);

    [Fact]
    public void A_new_item_has_nothing_reserved() =>
        Assert.Equal(0, StockItem.Create(AnySku).Reserved);

    private static void ApplyMove(StockItem item, Move move, int quantity)
    {
        switch (move)
        {
            case Move.Receive: item.Receive(Quantity.From(quantity)); break;
            case Move.Issue: item.Issue(Quantity.From(quantity)); break;
            case Move.Reserve: item.Reserve(Quantity.From(quantity)); break;
            case Move.Release: item.Release(Quantity.From(quantity)); break;
            case Move.StartCount: item.StartCount(); break;
            case Move.PostCount: item.PostCount(CountedQuantity.From(quantity)); break;
            case Move.CancelCount: item.CancelCount(); break;
            case Move.WriteOff: StockAdjustment.Apply(AdjustmentId, item, AdjustmentReason.Lost, Quantity.From(quantity), default); break;
            case Move.AddFound: StockAdjustment.Apply(AdjustmentId, item, AdjustmentReason.Found, Quantity.From(quantity), default); break;
            case Move.Ship:
                SalesOrder.Restore(OrderId, Customer.Parse("C"), SalesOrderStatus.Open, [(item.Sku, quantity)])
                    .Ship(new Dictionary<Sku, StockItem> { [item.Sku] = item });
                break;
        }
    }

    private static void Apply(StockItem item, Op op, int quantity)
    {
        if (op == Op.Receive)
        {
            item.Receive(Quantity.From(quantity));
        }
        else
        {
            item.Issue(Quantity.From(quantity));
        }
    }
}
