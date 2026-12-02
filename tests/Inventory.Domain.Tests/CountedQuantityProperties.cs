using CsCheck;
using Inventory.Domain.Stock;

namespace Inventory.Domain.Tests;

public class CountedQuantityProperties
{
    [Fact]
    public void Zero_or_more_is_accepted_and_negative_is_rejected() =>
        Gen.OneOf(Gen.Int[-3, 3], Gen.Int, Gen.Const(int.MinValue), Gen.Const(int.MaxValue)).Sample(value =>
        {
            if (value >= 0)
            {
                var counted = CountedQuantity.From(value);
                Assert.Equal(value, counted.Value);
                Assert.Equal(value.ToString(System.Globalization.CultureInfo.InvariantCulture), counted.ToString());
            }
            else
            {
                var error = Assert.Throws<DomainException>(() => CountedQuantity.From(value));
                Assert.Equal($"Counted quantity cannot be negative (was {value}).", error.Message);
            }
        });
}
