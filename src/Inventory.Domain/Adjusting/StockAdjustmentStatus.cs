namespace Inventory.Domain.Adjusting;

/// <summary>Where a stock adjustment is in its life.</summary>
public enum StockAdjustmentStatus
{
    /// <summary>The adjustment changed stock on hand. It can be reversed once.</summary>
    Applied = 0,

    /// <summary>The adjustment was a mistake and its units were moved back. Nothing more can happen.</summary>
    Reversed = 1,
}
