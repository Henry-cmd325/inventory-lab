namespace Inventory.Domain.Purchasing;

/// <summary>Identifies a purchase order. The caller creates it (the domain never calls <see cref="Guid.NewGuid"/>).</summary>
public readonly record struct PurchaseOrderId
{
    public Guid Value { get; }

    private PurchaseOrderId(Guid value) => Value = value;

    /// <summary>An id is never the empty GUID.</summary>
    public static PurchaseOrderId From(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainException("Purchase order id cannot be empty.");
        }

        return new PurchaseOrderId(value);
    }

    /// <summary>Reads an id from user input (a GUID such as <c>3f2b...</c>). Throws <see cref="DomainException"/> when it is not a GUID or is empty.</summary>
    public static PurchaseOrderId Parse(string? input)
    {
        if (!Guid.TryParse(input, out var value))
        {
            throw new DomainException($"Purchase order id must be a GUID (was '{input}').");
        }

        return From(value);
    }

    public override string ToString() => Value.ToString();
}
