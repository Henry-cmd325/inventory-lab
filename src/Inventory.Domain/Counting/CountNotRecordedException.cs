namespace Inventory.Domain.Counting;

/// <summary>A count was posted before anyone recorded what was on the shelf. The API answers 409.</summary>
public sealed class CountNotRecordedException(StockCountId id)
    : DomainException($"Cannot post stock count {id}: no counted quantity is recorded yet.");
