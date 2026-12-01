using CsCheck;
using Inventory.Domain;
using Inventory.Domain.Purchasing;

namespace Inventory.Domain.Tests;

public class PurchaseOrderIdProperties
{
    [Fact]
    public void Any_non_empty_guid_is_an_id_and_round_trips() =>
        Gen.Guid.Where(g => g != Guid.Empty).Sample(g =>
        {
            var id = PurchaseOrderId.From(g);
            Assert.Equal(g, id.Value);
            Assert.Equal(id, PurchaseOrderId.From(Guid.Parse(id.ToString())));
        });

    [Fact]
    public void The_empty_guid_is_rejected()
    {
        var ex = Assert.Throws<DomainException>(() => PurchaseOrderId.From(Guid.Empty));
        Assert.Equal("Purchase order id cannot be empty.", ex.Message);
    }

    [Fact]
    public void Parse_reads_any_guid_text_and_rejects_anything_else()
    {
        Gen.Guid.Where(g => g != Guid.Empty).Sample(g => Assert.Equal(g, PurchaseOrderId.Parse(g.ToString("N")).Value));
        Gen.String[Gen.Char["xyz-12"], 0, 40].Select(s => (string?)s).Sample(input =>
        {
            var ex = Assert.Throws<DomainException>(() => PurchaseOrderId.Parse(input));
            Assert.Equal($"Purchase order id must be a GUID (was '{input}').", ex.Message);
        });
        Assert.Equal("Purchase order id cannot be empty.", Assert.Throws<DomainException>(() => PurchaseOrderId.Parse(Guid.Empty.ToString())).Message);
    }
}
