namespace Inventory.Domain.Adjusting;

/// <summary>
/// Free text that explains an adjustment ("forklift hit pallet 7"). Optional: empty or blank input means no note.
/// Input is trimmed; a note has at most <see cref="MaxLength"/> characters.
/// </summary>
public readonly record struct AdjustmentNote
{
    public const int MaxLength = 200;

    /// <summary>The trimmed text; null when there is no note.</summary>
    public string? Value { get; }

    private AdjustmentNote(string? value) => Value = value;

    /// <summary>Reads a note from user input. Throws <see cref="DomainException"/> when it is too long.</summary>
    public static AdjustmentNote From(string? input)
    {
        var trimmed = input?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return default;
        }

        if (trimmed.Length > MaxLength)
        {
            throw new DomainException($"Note must have at most {MaxLength} characters (was {trimmed.Length}).");
        }

        return new AdjustmentNote(trimmed);
    }
}
