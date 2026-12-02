namespace Inventory.Domain.Adjusting;

/// <summary>A reversal reached an adjustment that is already reversed. The API answers 409.</summary>
public sealed class AdjustmentAlreadyReversedException(StockAdjustmentId id)
    : DomainException($"Cannot reverse stock adjustment {id}: it is already reversed.")
{
    public StockAdjustmentId Id { get; } = id;
}
