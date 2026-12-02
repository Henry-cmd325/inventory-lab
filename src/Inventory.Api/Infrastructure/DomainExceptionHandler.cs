using Inventory.Domain;
using Inventory.Domain.Adjusting;
using Inventory.Domain.Counting;
using Inventory.Domain.Purchasing;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Diagnostics;

namespace Inventory.Api.Infrastructure;

/// <summary>Turns broken business rules into ProblemDetails answers. Handlers never catch these exceptions.</summary>
internal sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            InsufficientStockException => (StatusCodes.Status409Conflict, "Insufficient stock"),
            ReservationExceededException => (StatusCodes.Status409Conflict, "Not enough reserved"),
            PurchaseOrderNotOpenException => (StatusCodes.Status409Conflict, "Purchase order not open"),
            OverReceiptException => (StatusCodes.Status409Conflict, "More than outstanding"),
            StockBeingCountedException => (StatusCodes.Status409Conflict, "Stock being counted"),
            StockNotBeingCountedException => (StatusCodes.Status409Conflict, "Stock not being counted"),
            CountBelowReservedException => (StatusCodes.Status409Conflict, "Count below reserved"),
            StockCountNotOpenException => (StatusCodes.Status409Conflict, "Stock count not open"),
            CountNotRecordedException => (StatusCodes.Status409Conflict, "Count not recorded"),
            AdjustmentAlreadyReversedException => (StatusCodes.Status409Conflict, "Adjustment already reversed"),
            OnHandLimitExceededException => (StatusCodes.Status409Conflict, "On hand limit exceeded"),
            ConcurrencyConflictException => (StatusCodes.Status409Conflict, "Concurrent update"),
            DomainException => (StatusCodes.Status400BadRequest, "Business rule broken"),
            _ => (0, string.Empty),
        };

        if (status == 0)
        {
            return false;
        }

        context.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            Exception = exception,
            ProblemDetails = { Status = status, Title = title, Detail = exception.Message },
        });
    }
}
