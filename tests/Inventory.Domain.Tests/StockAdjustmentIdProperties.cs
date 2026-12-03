using CsCheck;
using Inventory.Domain.Adjusting;

namespace Inventory.Domain.Tests;

public class StockAdjustmentIdProperties
{
    [Fact]
    public void Parse_round_trips_any_non_empty_guid() =>
        Gen.Guid.Where(g => g != Guid.Empty).Sample(g =>
        {
            var id = StockAdjustmentId.From(g);
            Assert.Equal(id, StockAdjustmentId.Parse(id.ToString()));
            Assert.Equal(g, id.Value);
        });

    [Fact]
    public void The_empty_guid_is_rejected()
    {
        Assert.Equal("Stock adjustment id cannot be empty.", Assert.Throws<DomainException>(() => StockAdjustmentId.From(Guid.Empty)).Message);
        Assert.Equal("Stock adjustment id cannot be empty.", Assert.Throws<DomainException>(() => StockAdjustmentId.Parse(Guid.Empty.ToString())).Message);
    }

    [Fact]
    public void Text_that_is_not_a_guid_is_rejected() =>
        Gen.String.Where(s => !Guid.TryParse(s, out _)).Sample(s =>
        {
            var error = Assert.Throws<DomainException>(() => StockAdjustmentId.Parse(s));
            Assert.Equal($"Stock adjustment id must be a GUID (was '{s}').", error.Message);
        });
}
