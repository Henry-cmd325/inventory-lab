using CsCheck;
using Inventory.Domain.Counting;

namespace Inventory.Domain.Tests;

public class StockCountIdProperties
{
    [Fact]
    public void Parse_round_trips_any_non_empty_guid() =>
        Gen.Guid.Where(g => g != Guid.Empty).Sample(g =>
        {
            var id = StockCountId.From(g);
            Assert.Equal(id, StockCountId.Parse(id.ToString()));
            Assert.Equal(g, id.Value);
        });

    [Fact]
    public void The_empty_guid_is_rejected()
    {
        Assert.Equal("Stock count id cannot be empty.", Assert.Throws<DomainException>(() => StockCountId.From(Guid.Empty)).Message);
        Assert.Equal("Stock count id cannot be empty.", Assert.Throws<DomainException>(() => StockCountId.Parse(Guid.Empty.ToString())).Message);
    }

    [Fact]
    public void Text_that_is_not_a_guid_is_rejected() =>
        Gen.String.Where(s => !Guid.TryParse(s, out _)).Sample(s =>
        {
            var error = Assert.Throws<DomainException>(() => StockCountId.Parse(s));
            Assert.Equal($"Stock count id must be a GUID (was '{s}').", error.Message);
        });
}
