namespace Inventory.Domain.Adjusting;

/// <summary>Identifies a stock adjustment. The caller creates it (the domain never calls <see cref="Guid.NewGuid"/>).</summary>
public readonly record struct StockAdjustmentId
{
    public Guid Value { get; }

    private StockAdjustmentId(Guid value) => Value = value;

    /// <summary>An id is never the empty GUID.</summary>
    public static StockAdjustmentId From(Guid value)
    {
        if (value == Guid.Empty)
        {
            throw new DomainException("Stock adjustment id cannot be empty.");
        }

        return new StockAdjustmentId(value);
    }

    /// <summary>Reads an id from user input. Throws <see cref="DomainException"/> when it is not a GUID or is empty.</summary>
    public static StockAdjustmentId Parse(string? input)
    {
        if (!Guid.TryParse(input, out var value))
        {
            throw new DomainException($"Stock adjustment id must be a GUID (was '{input}').");
        }

        return From(value);
    }

    public override string ToString() => Value.ToString();
}
