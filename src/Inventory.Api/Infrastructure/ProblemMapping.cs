using Inventory.Domain;
using Inventory.Domain.Adjusting;
using Inventory.Domain.Counting;
using Inventory.Domain.Purchasing;
using Inventory.Domain.Selling;
using Inventory.Domain.Stock;

namespace Inventory.Api.Infrastructure;

/// <summary>
/// The one place that turns errors into HTTP answers: every exception type the API answers with 400 or 409, listed by its
/// exact type. <see cref="DomainExceptionHandler"/> uses it; slices never build 400 or 409 answers themselves.
/// The architecture tests fail when a <see cref="DomainException"/> type is missing here, so a new rule can never fall
/// back to a status by accident.
/// <para>
/// 400 or 409: could the same request succeed later against the resource that holds the rule (the stock item, the order,
/// the count), after its state changes? Yes is 409, no is 400. A plain <see cref="DomainException"/> is always 400.
/// </para>
/// </summary>
public static class ProblemMapping
{
    public static IReadOnlyDictionary<Type, (int Status, string Title)> ByType { get; } = new Dictionary<Type, (int, string)>
    {
        [typeof(DomainException)] = (StatusCodes.Status400BadRequest, "Business rule broken"),
        [typeof(InsufficientStockException)] = (StatusCodes.Status409Conflict, "Insufficient stock"),
        [typeof(ReservationExceededException)] = (StatusCodes.Status409Conflict, "Not enough reserved"),
        [typeof(OnHandLimitExceededException)] = (StatusCodes.Status409Conflict, "On hand limit exceeded"),
        [typeof(StockBeingCountedException)] = (StatusCodes.Status409Conflict, "Stock being counted"),
        [typeof(StockNotBeingCountedException)] = (StatusCodes.Status409Conflict, "Stock not being counted"),
        [typeof(CountBelowReservedException)] = (StatusCodes.Status409Conflict, "Count below reserved"),
        [typeof(PurchaseOrderNotOpenException)] = (StatusCodes.Status409Conflict, "Purchase order not open"),
        [typeof(OverReceiptException)] = (StatusCodes.Status409Conflict, "More than outstanding"),
        [typeof(StockCountNotOpenException)] = (StatusCodes.Status409Conflict, "Stock count not open"),
        [typeof(CountNotRecordedException)] = (StatusCodes.Status409Conflict, "Count not recorded"),
        [typeof(AdjustmentAlreadyReversedException)] = (StatusCodes.Status409Conflict, "Adjustment already reversed"),
        [typeof(SalesOrderNotOpenException)] = (StatusCodes.Status409Conflict, "Sales order not open"),
        [typeof(ConcurrencyConflictException)] = (StatusCodes.Status409Conflict, "Concurrent update"),
    };

    /// <summary>The answer for <paramref name="exception"/>, by its exact type; null for anything not listed (a 500).</summary>
    public static (int Status, string Title)? For(Exception exception) =>
        ByType.TryGetValue(exception.GetType(), out var answer) ? answer : null;
}
