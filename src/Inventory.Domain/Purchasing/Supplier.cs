namespace Inventory.Domain.Purchasing;

/// <summary>
/// The supplier a purchase order is placed with: 1 to <see cref="MaxLength"/> characters after trimming.
/// </summary>
public readonly record struct Supplier
{
    public const int MaxLength = 100;

    public string Name { get; }

    private Supplier(string name) => Name = name;

    /// <summary>Reads a supplier name from user input. Throws <see cref="DomainException"/> when it is empty or too long.</summary>
    public static Supplier Parse(string? input)
    {
        var trimmed = input?.Trim() ?? string.Empty;
        if (trimmed.Length is 0 or > MaxLength)
        {
            throw new DomainException($"Supplier must have 1 to {MaxLength} characters (was {trimmed.Length}).");
        }

        return new Supplier(trimmed);
    }

    public override string ToString() => Name;
}
