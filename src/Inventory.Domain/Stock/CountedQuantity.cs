namespace Inventory.Domain.Stock;

/// <summary>
/// The number of units someone found on the shelf during a count: zero or more (an empty shelf is a valid count).
/// </summary>
public readonly record struct CountedQuantity
{
    public int Value { get; }

    private CountedQuantity(int value) => Value = value;

    /// <summary>Reads a counted quantity from user input. Throws <see cref="DomainException"/> when it is negative.</summary>
    public static CountedQuantity From(int value)
    {
        if (value < 0)
        {
            throw new DomainException($"Counted quantity cannot be negative (was {value}).");
        }

        return new CountedQuantity(value);
    }

    public override string ToString() => Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
