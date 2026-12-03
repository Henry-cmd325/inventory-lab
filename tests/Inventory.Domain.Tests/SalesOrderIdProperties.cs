using CsCheck;
using Inventory.Domain.Selling;

namespace Inventory.Domain.Tests;

public class SalesOrderIdProperties
{
    [Fact]
    public void Parse_round_trips_any_non_empty_guid() =>
        Gen.Guid.Where(g => g != Guid.Empty).Sample(g =>
        {
            var id = SalesOrderId.From(g);
            Assert.Equal(id, SalesOrderId.Parse(id.ToString()));
            Assert.Equal(g, id.Value);
        });

    [Fact]
    public void The_empty_guid_is_rejected()
    {
        Assert.Equal("Sales order id cannot be empty.", Assert.Throws<DomainException>(() => SalesOrderId.From(Guid.Empty)).Message);
        Assert.Equal("Sales order id cannot be empty.", Assert.Throws<DomainException>(() => SalesOrderId.Parse(Guid.Empty.ToString())).Message);
    }

    [Fact]
    public void Text_that_is_not_a_guid_is_rejected() =>
        Gen.String.Where(s => !Guid.TryParse(s, out _)).Sample(s =>
        {
            var error = Assert.Throws<DomainException>(() => SalesOrderId.Parse(s));
            Assert.Equal($"Sales order id must be a GUID (was '{s}').", error.Message);
        });
}
