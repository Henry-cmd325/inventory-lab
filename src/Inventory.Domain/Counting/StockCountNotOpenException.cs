namespace Inventory.Domain.Counting;

/// <summary>A result, a posting or a cancellation reached a count that is already posted or cancelled. The API answers 409.</summary>
public sealed class StockCountNotOpenException(StockCountId id, string action, StockCountStatus status)
    : DomainException($"Cannot {action} stock count {id}: it is {status.ToString().ToLowerInvariant()}.")
{
    public StockCountStatus Status { get; } = status;
}
