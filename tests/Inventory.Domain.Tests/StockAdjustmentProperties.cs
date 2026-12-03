using CsCheck;
using Inventory.Domain.Adjusting;
using Inventory.Domain.Stock;

namespace Inventory.Domain.Tests;

public class StockAdjustmentProperties
{
    private static readonly Sku AnySku = Sku.Parse("SKU-1");
    private static readonly AdjustmentNote NoNote = default;

    private static StockAdjustmentId NewId(int n) => StockAdjustmentId.From(new Guid(n + 1, 0, 0, new byte[8]));

    private enum Op { WriteOff, Found, Reverse, Reserve, Release, StartCount, CancelCount }

    /// <summary>
    /// How to pick a quantity. Random numbers almost never land on "exactly what is available", so the generator asks for the
    /// state-dependent edges on purpose and turns them into numbers when the step runs (see <see cref="Resolve"/>).
    /// </summary>
    private enum Pick { Random, Available, OneMoreThanAvailable, Reserved, OneMoreThanReserved, Invalid }

    private static readonly Gen<(Op Op, Pick Pick, int Random, AdjustmentReason Reason, int Index)> Step =
        Gen.Select(Gen.Enum<Op>(), Gen.Enum<Pick>(), Gen.Int[1, 30], Gen.Enum<AdjustmentReason>(), Gen.Int[0, 20]);

    private static int Resolve(Pick pick, int random, long onHand, long reserved) => pick switch
    {
        Pick.Available => (int)(onHand - reserved),
        Pick.OneMoreThanAvailable => (int)(onHand - reserved + 1),
        Pick.Reserved => (int)reserved,
        Pick.OneMoreThanReserved => (int)reserved + 1,
        Pick.Invalid => random % 2 == 0 ? 0 : Quantity.Max + 1,
        _ => random,
    };

    [Fact]
    public void Adjustments_and_reversals_keep_stock_matching_a_simple_model() =>
        Gen.Select(Gen.Int[0, 40], Gen.Int[0, 40], Step.Array[0, 60]).Where((onHand, reserved, _) => reserved <= onHand)
            .Sample((startOnHand, startReserved, steps) =>
            {
                var item = StockItem.Restore(AnySku, startOnHand, startReserved);
                long onHand = startOnHand, reserved = startReserved;
                var counting = false;
                var adjustments = new List<StockAdjustment>();
                var model = new List<(int Change, bool Reversed)>();

                foreach (var (op, pick, random, reason, index) in steps)
                {
                    var quantity = Resolve(pick, random, onHand, reserved);
                    var valid = quantity is >= 1 and <= Quantity.Max;
                    var available = onHand - reserved;
                    var target = adjustments.Count == 0 ? -1 : index % adjustments.Count;

                    switch (op)
                    {
                        case Op.WriteOff or Op.Found:
                        {
                            var adds = op == Op.Found;
                            var why = adds ? AdjustmentReason.Found : (AdjustmentReason)(index % 3);
                            var ok = valid && !counting && (adds || quantity <= available);
                            if (!valid)
                            {
                                Assert.Throws<DomainException>(() => Quantity.From(quantity));
                                break;
                            }

                            if (ok)
                            {
                                var adjustment = StockAdjustment.Apply(NewId(adjustments.Count), item, why, Quantity.From(quantity), NoNote);
                                adjustments.Add(adjustment);
                                model.Add((adds ? quantity : -quantity, false));
                                onHand += adds ? quantity : -quantity;
                                Assert.Equal(StockAdjustmentStatus.Applied, adjustment.Status);
                                Assert.Equal(why, adjustment.Reason);
                                Assert.Equal(quantity, adjustment.Quantity.Value);
                                Assert.Equal(AnySku, adjustment.Sku);
                            }
                            else
                            {
                                Assert.ThrowsAny<DomainException>(() =>
                                    StockAdjustment.Apply(NewId(99), item, why, Quantity.From(quantity), NoNote));
                            }

                            break;
                        }

                        case Op.Reverse when target >= 0:
                        {
                            var (change, reversed) = model[target];
                            var ok = !reversed && !counting && (change > 0 ? change <= available : true);
                            if (ok)
                            {
                                adjustments[target].Reverse(item);
                                model[target] = (change, true);
                                onHand -= change;
                            }
                            else
                            {
                                Assert.ThrowsAny<DomainException>(() => adjustments[target].Reverse(item));
                            }

                            break;
                        }

                        case Op.Reserve when valid && !counting && quantity <= available:
                            item.Reserve(Quantity.From(quantity));
                            reserved += quantity;
                            break;
                        case Op.Release when valid && quantity <= reserved:
                            item.Release(Quantity.From(quantity));
                            reserved -= quantity;
                            break;
                        case Op.StartCount when !counting:
                            item.StartCount();
                            counting = true;
                            break;
                        case Op.CancelCount when counting:
                            item.CancelCount();
                            counting = false;
                            break;
                    }

                    Assert.Equal(onHand, item.OnHand);
                    Assert.Equal(reserved, item.Reserved);
                    Assert.InRange(item.Reserved, 0, item.OnHand);
                    for (var i = 0; i < adjustments.Count; i++)
                    {
                        Assert.Equal(model[i].Change, adjustments[i].Change);
                        Assert.Equal(model[i].Reversed ? StockAdjustmentStatus.Reversed : StockAdjustmentStatus.Applied, adjustments[i].Status);
                    }
                }
            });

    [Fact]
    public void A_rejected_adjustment_or_reversal_changes_nothing() =>
        Gen.Select(Gen.Int[0, 50], Gen.Int[0, 50], Gen.Enum<AdjustmentReason>(), Gen.Int[1, 120], Gen.Bool)
            .Where((onHand, reserved, _, _, _) => reserved <= onHand)
            .Sample((onHand, reserved, reason, quantity, counting) =>
            {
                var item = StockItem.Restore(AnySku, onHand, reserved, counting);
                try
                {
                    StockAdjustment.Apply(NewId(1), item, reason, Quantity.From(quantity), NoNote);
                }
                catch (DomainException)
                {
                    Assert.Equal((onHand, reserved, counting), (item.OnHand, item.Reserved, item.BeingCounted));
                }

                var applied = StockAdjustment.Restore(NewId(2), AnySku, reason, quantity, null, StockAdjustmentStatus.Applied);
                var before = item.OnHand;
                try
                {
                    applied.Reverse(item);
                }
                catch (DomainException)
                {
                    Assert.Equal(before, item.OnHand);
                    Assert.Equal(StockAdjustmentStatus.Applied, applied.Status);
                }
            });

    [Fact]
    public void Applying_then_reversing_returns_the_stock_to_the_start() =>
        Gen.Select(Gen.Int[0, 1000], Gen.Int[0, 1000], Gen.Enum<AdjustmentReason>(), Gen.Int[1, 1000])
            .Where((onHand, reserved, reason, quantity) => reserved <= onHand && (reason == AdjustmentReason.Found || quantity <= onHand - reserved))
            .Sample((onHand, reserved, reason, quantity) =>
            {
                var item = StockItem.Restore(AnySku, onHand, reserved);
                var adjustment = StockAdjustment.Apply(NewId(1), item, reason, Quantity.From(quantity), NoNote);
                Assert.Equal(onHand + adjustment.Change, item.OnHand);
                adjustment.Reverse(item);
                Assert.Equal(onHand, item.OnHand);
                Assert.Equal(reserved, item.Reserved);
                Assert.Equal(StockAdjustmentStatus.Reversed, adjustment.Status);
            });

    [Fact]
    public void Everything_available_can_be_written_off_and_one_more_cannot() =>
        Gen.Select(Gen.Int[1, 1000], Gen.Int[0, 1000], Gen.Enum<AdjustmentReason>().Where(r => r != AdjustmentReason.Found))
            .Sample((available, reserved, reason) =>
            {
                var item = StockItem.Restore(AnySku, available + reserved, reserved);
                var tooMany = Assert.Throws<InsufficientStockException>(() =>
                    StockAdjustment.Apply(NewId(1), item, reason, Quantity.From(available + 1), NoNote));
                Assert.Equal(reserved == 0
                    ? $"Cannot write off {available + 1} of SKU-1: only {available} on hand."
                    : $"Cannot write off {available + 1} of SKU-1: only {available} available ({available + reserved} on hand, {reserved} reserved).", tooMany.Message);

                StockAdjustment.Apply(NewId(2), item, reason, Quantity.From(available), NoNote);
                Assert.Equal(reserved, item.OnHand);
                Assert.Equal(0, item.Available);
            });

    [Fact]
    public void Reversing_found_units_takes_only_available_stock() =>
        Gen.Select(Gen.Int[1, 1000], Gen.Int[1, 1000]).Sample((found, reservedAfter) =>
        {
            var item = StockItem.Create(AnySku);
            var adjustment = StockAdjustment.Apply(NewId(1), item, AdjustmentReason.Found, Quantity.From(found), NoNote);
            item.Reserve(Quantity.From(Math.Min(found, reservedAfter)));
            var reserved = item.Reserved;
            var error = Assert.Throws<InsufficientStockException>(() => adjustment.Reverse(item));
            Assert.Equal($"Cannot reverse an adjustment of {found} of SKU-1: only {found - reserved} available ({found} on hand, {reserved} reserved).", error.Message);

            item.Release(Quantity.From(reserved));
            adjustment.Reverse(item);
            Assert.Equal(0, item.OnHand);
        });

    [Fact]
    public void An_adjustment_is_reversed_at_most_once() =>
        Gen.Select(Gen.Enum<AdjustmentReason>(), Gen.Int[1, 100]).Sample((reason, quantity) =>
        {
            var item = StockItem.Restore(AnySku, 1000);
            var adjustment = StockAdjustment.Apply(NewId(7), item, reason, Quantity.From(quantity), NoNote);
            adjustment.Reverse(item);
            var onHand = item.OnHand;

            var error = Assert.Throws<AdjustmentAlreadyReversedException>(() => adjustment.Reverse(item));
            Assert.Equal($"Cannot reverse stock adjustment {NewId(7)}: it is already reversed.", error.Message);
            Assert.Equal(NewId(7), error.Id);
            Assert.Equal(onHand, item.OnHand);
        });

    [Fact]
    public void Nothing_is_adjusted_or_reversed_while_the_sku_is_counted() =>
        Gen.Select(Gen.Enum<AdjustmentReason>(), Gen.Int[1, 100]).Sample((reason, quantity) =>
        {
            var item = StockItem.Restore(AnySku, 1000);
            var adjustment = StockAdjustment.Apply(NewId(1), item, reason, Quantity.From(quantity), NoNote);
            item.StartCount();
            var onHand = item.OnHand;

            var apply = Assert.Throws<StockBeingCountedException>(() => StockAdjustment.Apply(NewId(2), item, reason, Quantity.From(quantity), NoNote));
            var action = reason == AdjustmentReason.Found ? "add found units to" : "write off";
            Assert.Equal($"Cannot {action} SKU-1: it is being counted. Post or cancel the count first.", apply.Message);

            var reverse = Assert.Throws<StockBeingCountedException>(() => adjustment.Reverse(item));
            Assert.Equal("Cannot reverse an adjustment of SKU-1: it is being counted. Post or cancel the count first.", reverse.Message);
            Assert.Equal(onHand, item.OnHand);
            Assert.Equal(StockAdjustmentStatus.Applied, adjustment.Status);
        });

    [Fact]
    public void Found_units_never_push_on_hand_past_the_maximum() =>
        Gen.Int[1, Quantity.Max].Sample(quantity =>
        {
            var full = StockItem.Restore(AnySku, StockItem.MaxOnHand - quantity);
            StockAdjustment.Apply(NewId(1), full, AdjustmentReason.Found, Quantity.From(quantity), NoNote);
            Assert.Equal(StockItem.MaxOnHand, full.OnHand);

            var almost = StockItem.Restore(AnySku, StockItem.MaxOnHand - quantity + 1);
            var error = Assert.Throws<OnHandLimitExceededException>(() =>
                StockAdjustment.Apply(NewId(2), almost, AdjustmentReason.Found, Quantity.From(quantity), NoNote));
            Assert.Equal($"Cannot add {quantity} to SKU-1: on hand would exceed the maximum of {StockItem.MaxOnHand} ({StockItem.MaxOnHand - quantity + 1} on hand).", error.Message);
            Assert.Equal((AnySku, quantity, StockItem.MaxOnHand - quantity + 1), (error.Sku, error.Requested, error.OnHand));
            Assert.Equal(StockItem.MaxOnHand - quantity + 1, almost.OnHand);
        });

    [Fact]
    public void Reversing_a_write_off_never_pushes_on_hand_past_the_maximum()
    {
        var item = StockItem.Restore(AnySku, 10);
        var writeOff = StockAdjustment.Apply(NewId(1), item, AdjustmentReason.Lost, Quantity.From(10), NoNote);
        var full = StockItem.Restore(AnySku, StockItem.MaxOnHand - 9);
        Assert.Throws<OnHandLimitExceededException>(() => writeOff.Reverse(full));
        Assert.Equal(StockAdjustmentStatus.Applied, writeOff.Status);
    }

    [Fact]
    public void An_adjustment_is_reversed_only_on_the_stock_of_its_own_sku()
    {
        var item = StockItem.Restore(AnySku, 10);
        var adjustment = StockAdjustment.Apply(NewId(1), item, AdjustmentReason.Damaged, Quantity.From(3), NoNote);
        var other = StockItem.Restore(Sku.Parse("OTHER"), 10);

        var error = Assert.Throws<DomainException>(() => adjustment.Reverse(other));
        Assert.Equal($"Stock adjustment {NewId(1)} of SKU-1 cannot be reversed on the stock of OTHER.", error.Message);
        Assert.Equal(10, other.OnHand);
        Assert.Equal(StockAdjustmentStatus.Applied, adjustment.Status);
    }

    [Fact]
    public void The_change_is_positive_only_for_found_units() =>
        Gen.Select(Gen.Enum<AdjustmentReason>(), Gen.Int[1, Quantity.Max]).Sample((reason, quantity) =>
        {
            var expected = reason == AdjustmentReason.Found ? quantity : -quantity;
            Assert.Equal(expected, StockAdjustment.ChangeOf(reason, quantity));
            Assert.Equal(expected, StockAdjustment.Restore(NewId(1), AnySku, reason, quantity, null, StockAdjustmentStatus.Applied).Change);
        });

    [Fact]
    public void Apply_keeps_the_note() =>
        Gen.String[Gen.Char.AlphaNumeric, 0, AdjustmentNote.MaxLength].Sample(text =>
        {
            var item = StockItem.Restore(AnySku, 10);
            var adjustment = StockAdjustment.Apply(NewId(1), item, AdjustmentReason.Found, Quantity.From(1), AdjustmentNote.From(text));
            Assert.Equal(AdjustmentNote.From(text), adjustment.Note);
            Assert.Equal(NewId(1), adjustment.Id);
        });

    [Fact]
    public void Restore_keeps_valid_values() =>
        Gen.Select(Gen.Enum<AdjustmentReason>(), Gen.Int[1, Quantity.Max], Gen.Enum<StockAdjustmentStatus>(), Gen.String[Gen.Char.AlphaNumeric, 0, 20])
            .Sample((reason, quantity, status, note) =>
            {
                var adjustment = StockAdjustment.Restore(NewId(3), AnySku, reason, quantity, note, status);
                Assert.Equal((NewId(3), AnySku, reason, quantity, status), (adjustment.Id, adjustment.Sku, adjustment.Reason, adjustment.Quantity.Value, adjustment.Status));
                Assert.Equal(AdjustmentNote.From(note), adjustment.Note);
            });

    [Fact]
    public void Restore_rejects_unknown_reasons_and_statuses_and_invalid_values()
    {
        Assert.Equal($"Stock adjustment {NewId(1)} has an unknown reason (9).",
            Assert.Throws<DomainException>(() => StockAdjustment.Restore(NewId(1), AnySku, (AdjustmentReason)9, 1, null, StockAdjustmentStatus.Applied)).Message);
        Assert.Equal($"Stock adjustment {NewId(1)} has an unknown status (-1).",
            Assert.Throws<DomainException>(() => StockAdjustment.Restore(NewId(1), AnySku, AdjustmentReason.Lost, 1, null, (StockAdjustmentStatus)(-1))).Message);
        Assert.Throws<DomainException>(() => StockAdjustment.Restore(NewId(1), AnySku, AdjustmentReason.Lost, 0, null, StockAdjustmentStatus.Applied));
        Assert.Throws<DomainException>(() => StockAdjustment.Restore(NewId(1), AnySku, AdjustmentReason.Lost, 1, new string('x', AdjustmentNote.MaxLength + 1), StockAdjustmentStatus.Applied));
    }
}
