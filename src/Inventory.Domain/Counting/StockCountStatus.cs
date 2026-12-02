namespace Inventory.Domain.Counting;

/// <summary>Where a stock count is in its life.</summary>
public enum StockCountStatus
{
    /// <summary>The SKU is frozen. A counted quantity can be recorded (and corrected), then the count is posted or cancelled.</summary>
    Open = 0,

    /// <summary>The counted quantity became the stock on hand. Nothing more can happen.</summary>
    Posted = 1,

    /// <summary>The count was abandoned; stock on hand did not change. Nothing more can happen.</summary>
    Cancelled = 2,
}
