using CsCheck;
using Inventory.Domain.Counting;
using Inventory.Domain.Stock;

namespace Inventory.Domain.Tests;

public class StockCountProperties
{
    private static readonly Sku AnySku = Sku.Parse("SKU-1");
    private static readonly StockCountId AnyId = StockCountId.From(Guid.Parse("8d2c1f8e-7a4b-4c55-9d1e-2b3f4a5c6d7e"));

    private enum Op { Record, Post, Cancel }

    private static readonly Gen<(Op Op, int Counted)> Operation =
        Gen.Select(Gen.Enum<Op>(), Gen.OneOf(Gen.Int[-2, 50], Gen.Const(int.MaxValue), Gen.Const(int.MinValue)));

    [Fact]
    public void A_count_follows_its_life_and_matches_a_simple_model() =>
        Gen.Select(Gen.Int[0, 50], Operation.Array[0, 30]).Sample((onHand, ops) =>
        {
            var count = StockCount.Open(AnyId, StockItem.Restore(AnySku, onHand));
            var status = StockCountStatus.Open;
            int? counted = null;

            foreach (var (op, value) in ops)
            {
                var open = status == StockCountStatus.Open;
                var expectedOk = op switch
                {
                    Op.Record => open && value >= 0,
                    Op.Post => open && counted is not null,
                    _ => open,
                };

                if (expectedOk)
                {
                    switch (op)
                    {
                        case Op.Record: count.Record(CountedQuantity.From(value)); counted = value; break;
                        case Op.Post: Assert.Equal(counted, count.Post().Value); status = StockCountStatus.Posted; break;
                        case Op.Cancel: count.Cancel(); status = StockCountStatus.Cancelled; break;
                    }
                }
                else
                {
                    Assert.ThrowsAny<DomainException>(() => Apply(count, op, value));
                }

                Assert.Equal(status, count.Status);
                Assert.Equal(counted, count.Counted);
                Assert.Equal(onHand, count.Expected);
                Assert.Equal(counted - onHand, count.Variance);
                Assert.Equal(AnySku, count.Sku);
                Assert.Equal(AnyId, count.Id);
            }
        });

    [Fact]
    public void Opening_a_count_expects_the_stock_on_hand_and_records_nothing() =>
        Gen.Select(Gen.Int[0, int.MaxValue], Gen.Int[0, 100]).Where((onHand, reserved) => reserved <= onHand).Sample((onHand, reserved) =>
        {
            var count = StockCount.Open(AnyId, StockItem.Restore(AnySku, onHand, reserved));
            Assert.Equal(onHand, count.Expected);
            Assert.Null(count.Counted);
            Assert.Null(count.Variance);
            Assert.Equal(StockCountStatus.Open, count.Status);
        });

    [Fact]
    public void The_variance_is_counted_minus_expected_and_never_overflows() =>
        Gen.Select(Gen.Int[0, int.MaxValue], Gen.Int[0, int.MaxValue]).Sample((expected, counted) =>
        {
            var count = StockCount.Restore(AnyId, AnySku, StockCountStatus.Open, expected, null);
            count.Record(CountedQuantity.From(counted));
            Assert.Equal<long?>((long)counted - expected, count.Variance);
        });

    [Fact]
    public void Recording_again_replaces_the_earlier_result() =>
        Gen.Select(Gen.Int[0, 100], Gen.Int[0, 100]).Sample((first, second) =>
        {
            var count = StockCount.Restore(AnyId, AnySku, StockCountStatus.Open, 10, null);
            count.Record(CountedQuantity.From(first));
            count.Record(CountedQuantity.From(second));
            Assert.Equal(second, count.Counted);
        });

    [Fact]
    public void A_count_without_a_result_cannot_be_posted() =>
        Gen.Int[0, 100].Sample(expected =>
        {
            var count = StockCount.Restore(AnyId, AnySku, StockCountStatus.Open, expected, null);
            var error = Assert.Throws<CountNotRecordedException>(() => count.Post());
            Assert.Equal($"Cannot post stock count {AnyId}: no counted quantity is recorded yet.", error.Message);
            Assert.Equal(StockCountStatus.Open, count.Status);
        });

    [Theory]
    [InlineData(StockCountStatus.Posted, "posted")]
    [InlineData(StockCountStatus.Cancelled, "cancelled")]
    public void A_closed_count_accepts_nothing(StockCountStatus status, string text)
    {
        var count = StockCount.Restore(AnyId, AnySku, status, 5, 4);
        foreach (var (action, op) in new (string, Action)[]
        {
            ("record a result on", () => count.Record(CountedQuantity.From(1))),
            ("post", () => count.Post()),
            ("cancel", count.Cancel),
        })
        {
            var error = Assert.Throws<StockCountNotOpenException>(op);
            Assert.Equal($"Cannot {action} stock count {AnyId}: it is {text}.", error.Message);
            Assert.Equal(status, error.Status);
            Assert.Equal(status, count.Status);
            Assert.Equal(4, count.Counted);
        }
    }

    [Fact]
    public void Restore_checks_the_same_rules_and_keeps_valid_values() =>
        Gen.Select(Gen.Enum<StockCountStatus>(), Gen.Int[-3, 50], Gen.Int[-3, 50].Nullable()).Sample((status, expected, counted) =>
        {
            if (expected < 0)
            {
                var error = Assert.Throws<DomainException>(() => StockCount.Restore(AnyId, AnySku, status, expected, counted));
                Assert.Equal($"Expected stock of count {AnyId} cannot be negative (was {expected}).", error.Message);
            }
            else if (counted < 0)
            {
                var error = Assert.Throws<DomainException>(() => StockCount.Restore(AnyId, AnySku, status, expected, counted));
                Assert.Equal($"Counted quantity of count {AnyId} cannot be negative (was {counted}).", error.Message);
            }
            else if (status == StockCountStatus.Posted && counted is null)
            {
                var error = Assert.Throws<DomainException>(() => StockCount.Restore(AnyId, AnySku, status, expected, counted));
                Assert.Equal($"Stock count {AnyId} cannot be posted without a counted quantity.", error.Message);
            }
            else
            {
                var count = StockCount.Restore(AnyId, AnySku, status, expected, counted);
                Assert.Equal((status, expected, counted, AnySku, AnyId), (count.Status, count.Expected, count.Counted, count.Sku, count.Id));
            }
        });

    [Fact]
    public void Restore_rejects_an_unknown_status()
    {
        var error = Assert.Throws<DomainException>(() => StockCount.Restore(AnyId, AnySku, (StockCountStatus)7, 0, null));
        Assert.Equal($"Stock count {AnyId} has an unknown status (7).", error.Message);
    }

    [Fact]
    public void Restore_accepts_zero_expected_and_zero_counted() =>
        Assert.Equal(0, StockCount.Restore(AnyId, AnySku, StockCountStatus.Posted, 0, 0).Variance);

    private static void Apply(StockCount count, Op op, int value)
    {
        switch (op)
        {
            case Op.Record: count.Record(CountedQuantity.From(value)); break;
            case Op.Post: count.Post(); break;
            case Op.Cancel: count.Cancel(); break;
        }
    }
}
