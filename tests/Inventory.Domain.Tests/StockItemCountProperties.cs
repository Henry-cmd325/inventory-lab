using CsCheck;
using Inventory.Domain.Stock;

namespace Inventory.Domain.Tests;

/// <summary>The rules a cycle count puts on one SKU. The model-based property for all moves is in <see cref="StockItemProperties"/>.</summary>
public class StockItemCountProperties
{
    private static readonly Sku AnySku = Sku.Parse("SKU-1");

    /// <summary>On hand and reserved with reserved between 0 and on hand, including the edges.</summary>
    private static readonly Gen<(int OnHand, int Reserved)> Stock =
        Gen.Select(Gen.Int[0, 1000], Gen.Int[0, 1000]).Where((onHand, reserved) => reserved <= onHand);

    [Fact]
    public void A_frozen_sku_cannot_be_received_issued_or_reserved() =>
        Gen.Select(Stock, Gen.Int[1, 100]).Sample((stock, quantity) =>
        {
            var item = StockItem.Restore(AnySku, stock.OnHand, stock.Reserved, beingCounted: true);
            foreach (var (action, move) in new (string, Action)[]
            {
                ("receive", () => item.Receive(Quantity.From(quantity))),
                ("issue", () => item.Issue(Quantity.From(quantity))),
                ("reserve", () => item.Reserve(Quantity.From(quantity))),
                ("start a count of", item.StartCount),
            })
            {
                var error = Assert.Throws<StockBeingCountedException>(move);
                Assert.Equal($"Cannot {action} SKU-1: it is being counted. Post or cancel the count first.", error.Message);
                Assert.Equal(AnySku, error.Sku);
                Assert.Equal(stock.OnHand, item.OnHand);
                Assert.Equal(stock.Reserved, item.Reserved);
                Assert.True(item.BeingCounted);
            }
        });

    [Fact]
    public void Reserved_stock_can_be_released_while_counting() =>
        Gen.Select(Gen.Int[1, 1000], Gen.Int[0, 1000]).Sample((reserved, free) =>
        {
            var item = StockItem.Restore(AnySku, reserved + free, reserved, beingCounted: true);
            item.Release(Quantity.From(reserved));
            Assert.Equal(0, item.Reserved);
            Assert.True(item.BeingCounted);
        });

    [Fact]
    public void Posting_a_count_sets_on_hand_and_unfreezes() =>
        Gen.Select(Stock, Gen.Int[0, 2000]).Where((stock, counted) => counted >= stock.Reserved).Sample((stock, counted) =>
        {
            var item = StockItem.Restore(AnySku, stock.OnHand, stock.Reserved);
            item.StartCount();
            Assert.True(item.BeingCounted);
            item.PostCount(CountedQuantity.From(counted));
            Assert.Equal(counted, item.OnHand);
            Assert.Equal(stock.Reserved, item.Reserved);
            Assert.False(item.BeingCounted);
            item.Receive(Quantity.From(1));
            Assert.Equal(counted + 1, item.OnHand);
        });

    [Fact]
    public void A_count_below_reserved_is_rejected_and_changes_nothing() =>
        Gen.Select(Gen.Int[1, 1000], Gen.Int[0, 1000], Gen.Int[1, 1000])
            .Where((reserved, free, shortBy) => shortBy <= reserved)
            .Sample((reserved, free, shortBy) =>
            {
                var item = StockItem.Restore(AnySku, reserved + free, reserved, beingCounted: true);
                var counted = reserved - shortBy;
                var error = Assert.Throws<CountBelowReservedException>(() => item.PostCount(CountedQuantity.From(counted)));
                Assert.Equal($"Cannot post a count of {counted} for SKU-1: {reserved} are reserved. Release at least {shortBy} first.", error.Message);
                Assert.Equal(counted, error.Counted);
                Assert.Equal(reserved, error.Reserved);
                Assert.Equal(AnySku, error.Sku);
                Assert.Equal(reserved + free, item.OnHand);
                Assert.True(item.BeingCounted);
            });

    [Fact]
    public void A_count_equal_to_reserved_is_accepted() =>
        Gen.Int[0, 1000].Sample(reserved =>
        {
            var item = StockItem.Restore(AnySku, reserved + 7, reserved, beingCounted: true);
            item.PostCount(CountedQuantity.From(reserved));
            Assert.Equal(reserved, item.OnHand);
            Assert.Equal(0, item.Available);
        });

    [Fact]
    public void Cancelling_a_count_keeps_on_hand_and_unfreezes() =>
        Stock.Sample(stock =>
        {
            var item = StockItem.Restore(AnySku, stock.OnHand, stock.Reserved);
            item.StartCount();
            item.CancelCount();
            Assert.Equal(stock.OnHand, item.OnHand);
            Assert.Equal(stock.Reserved, item.Reserved);
            Assert.False(item.BeingCounted);
        });

    [Fact]
    public void Only_a_frozen_sku_can_post_or_cancel_a_count() =>
        Gen.Select(Stock, Gen.Int[0, 1000]).Sample((stock, counted) =>
        {
            var item = StockItem.Restore(AnySku, stock.OnHand, stock.Reserved);
            var post = Assert.Throws<StockNotBeingCountedException>(() => item.PostCount(CountedQuantity.From(counted)));
            Assert.Equal("Cannot post a count for SKU-1: it is not being counted.", post.Message);
            Assert.Equal(AnySku, post.Sku);
            var cancel = Assert.Throws<StockNotBeingCountedException>(item.CancelCount);
            Assert.Equal("Cannot cancel a count for SKU-1: it is not being counted.", cancel.Message);
            Assert.Equal(stock.OnHand, item.OnHand);
            Assert.False(item.BeingCounted);
        });

    [Fact]
    public void A_receipt_past_the_maximum_while_counting_is_refused_because_of_the_count()
    {
        // Both are state rules (409) now; the count is checked first, as for adjustments.
        var item = StockItem.Restore(AnySku, StockItem.MaxOnHand, 0, beingCounted: true);
        Assert.Throws<StockBeingCountedException>(() => item.Receive(Quantity.From(1)));
        Assert.Equal(StockItem.MaxOnHand, item.OnHand);
    }

    [Fact]
    public void Restore_keeps_the_count_flag() =>
        Gen.Bool.Sample(counting => Assert.Equal(counting, StockItem.Restore(AnySku, 3, 1, counting).BeingCounted));

    [Fact]
    public void A_new_item_is_not_being_counted() =>
        Assert.False(StockItem.Create(AnySku).BeingCounted);
}
