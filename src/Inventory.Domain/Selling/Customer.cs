namespace Inventory.Domain.Selling;

/// <summary>
/// The customer a sales order is for: 1 to <see cref="MaxLength"/> characters after trimming.
/// </summary>
public readonly record struct Customer
{
    public const int MaxLength = 100;

    public string Name { get; }

    private Customer(string name) => Name = name;

    /// <summary>Reads a customer name from user input. Throws <see cref="DomainException"/> when it is empty or too long.</summary>
    public static Customer Parse(string? input)
    {
        var trimmed = input?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxLength)
        {
            throw new DomainException($"Customer must have 1 to {MaxLength} characters (was {trimmed.Length}).");
        }

        return new Customer(trimmed);
    }

    public override string ToString() => Name;
}
