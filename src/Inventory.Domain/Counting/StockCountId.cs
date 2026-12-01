namespace Inventory.Domain.Counting;

/// <summary>Identifies a stock count. The caller creates it (the domain never calls <see cref="Guid.NewGuid"/>).</summary>
public readonly record struct StockCountId
{
    public Guid Value { get; }

    private StockCountId(Guid value) => Value = value;

    /// <summary>An id is never the empty GUID.</summary>
    public static StockCountId From(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainException("Stock count id cannot be empty.");
        }

        return new StockCountId(value);
    }

    /// <summary>Reads an id from user input. Throws <see cref="DomainException"/> when it is not a GUID or is empty.</summary>
    public static StockCountId Parse(string? input)
    {
        if (!Guid.TryParse(input, out var value))
        {
            throw new DomainException($"Stock count id must be a GUID (was '{input}').");
        }

        return From(value);
    }

    public override string ToString() => Value.ToString();
}
