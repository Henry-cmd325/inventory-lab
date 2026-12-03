using Microsoft.AspNetCore.Diagnostics;

namespace Inventory.Api.Infrastructure;

/// <summary>Turns broken business rules into ProblemDetails answers, using <see cref="ProblemMapping"/>. Handlers never catch these exceptions.</summary>
internal sealed class DomainExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (ProblemMapping.For(exception) is not var (status, title))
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
