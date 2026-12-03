namespace Inventory.Domain.Adjusting;

/// <summary>Why stock on hand is adjusted. The reason decides the direction (see <see cref="AdjustmentReasons.Adds"/>).</summary>
public enum AdjustmentReason
{
    /// <summary>Units were broken or spoiled in the warehouse: they are written off.</summary>
    Damaged = 0,

    /// <summary>Units passed their expiry date: they are written off.</summary>
    Expired = 1,

    /// <summary>Units are missing and nobody knows where they went: they are written off.</summary>
    Lost = 2,

    /// <summary>Stray units turned up: they are added to stock on hand.</summary>
    Found = 3,
}

/// <summary>Rules and text of <see cref="AdjustmentReason"/>.</summary>
public static class AdjustmentReasons
{
    /// <summary>Reads a reason from user input: damaged, expired, lost or found, in any case. Throws <see cref="DomainException"/> otherwise.</summary>
    public static AdjustmentReason Parse(string? input) => input?.Trim().ToLowerInvariant() switch
    {
        "damaged" => AdjustmentReason.Damaged,
        "expired" => AdjustmentReason.Expired,
        "lost" => AdjustmentReason.Lost,
        "found" => AdjustmentReason.Found,
        _ => throw new DomainException($"Reason must be damaged, expired, lost or found (was '{input}')."),
    };

    /// <summary>The reason as it appears in JSON and in storage.</summary>
    public static string Text(AdjustmentReason reason) => reason switch
    {
        AdjustmentReason.Damaged => "damaged",
        AdjustmentReason.Expired => "expired",
        AdjustmentReason.Lost => "lost",
        AdjustmentReason.Found => "found",
        _ => throw Unknown(reason),
    };

    /// <summary>The reason decides the direction: found units are added; damaged, expired and lost units are written off.</summary>
    public static bool Adds(AdjustmentReason reason) => reason switch
    {
        AdjustmentReason.Found => true,
        AdjustmentReason.Damaged or AdjustmentReason.Expired or AdjustmentReason.Lost => false,
        _ => throw Unknown(reason),
    };

    private static DomainException Unknown(AdjustmentReason reason) => new($"Adjustment reason {(int)reason} is unknown.");
}
