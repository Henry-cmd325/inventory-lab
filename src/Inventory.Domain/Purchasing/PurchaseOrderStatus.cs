namespace Inventory.Domain.Purchasing;

/// <summary>Where a purchase order is in its life.</summary>
public enum PurchaseOrderStatus
{
    /// <summary>Goods are still expected. Receipts and cancellation are allowed.</summary>
    Open = 0,

    /// <summary>Every line was received in full. Nothing more can happen.</summary>
    Received = 1,

    /// <summary>The buyer cancelled the outstanding units. Nothing more can happen.</summary>
    Cancelled = 2,
}
