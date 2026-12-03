namespace Inventory.Domain.Selling;

/// <summary>Identifies a sales order. The caller creates it (the domain never calls <see cref="Guid.NewGuid"/>).</summary>
public readonly record struct SalesOrderId
{
    public Guid Value { get; }

    private SalesOrderId(Guid value) => Value = value;

    /// <summary>An id is never the empty GUID.</summary>
    public static SalesOrderId From(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainException("Sales order id cannot be empty.");
        }

        return new SalesOrderId(value);
    }

    /// <summary>Reads an id from user input. Throws <see cref="DomainException"/> when it is not a GUID or is empty.</summary>
    public static SalesOrderId Parse(string? input)
    {
        if (!Guid.TryParse(input, out var value))
        {
            throw new DomainException($"Sales order id must be a GUID (was '{input}').");
        }

        return From(value);
    }

    public override string ToString() => Value.ToString();
}
