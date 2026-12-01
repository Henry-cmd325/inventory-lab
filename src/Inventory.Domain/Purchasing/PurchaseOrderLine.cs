using Inventory.Domain.Stock;

namespace Inventory.Domain.Purchasing;

/// <summary>One SKU on a purchase order: how many units were ordered and how many have arrived so far. Only <see cref="PurchaseOrder"/> creates and changes lines.</summary>
public sealed record PurchaseOrderLine
{
    internal PurchaseOrderLine(Sku sku, int ordered, int received)
    {
        Sku = sku;
        Ordered = ordered;
        Received = received;
    }

    public Sku Sku { get; }

    /// <summary>Units ordered: between 1 and <see cref="Quantity.Max"/>.</summary>
    public int Ordered { get; }

    /// <summary>Units received so far: between 0 and <see cref="Ordered"/>.</summary>
    public int Received { get; init; }

    /// <summary>Units still expected: ordered minus received.</summary>
    public int Outstanding => Ordered - Received;
}
