using DentClinicHub.Application.Common;
using DentClinicHub.Infrastructure.Persistence;
using DentClinicHub.SharedKernel;
using Microsoft.AspNetCore.Diagnostics;

namespace DentClinicHub.Api.Infrastructure;

/// <summary>Maps known exceptions to Problem Details. No stack traces, SQL or personal data in responses.</summary>
internal sealed class ApiExceptionHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, title) = exception switch
        {
            NotFoundException => (StatusCodes.Status404NotFound, "Not found"),
            TenantIsolationException => (StatusCodes.Status404NotFound, "Not found"),
            ForbiddenException => (StatusCodes.Status403Forbidden, exception.Message),
            DentClinicHub.Domain.DomainValidationException => (StatusCodes.Status400BadRequest, exception.Message),
            DomainException => (StatusCodes.Status409Conflict, exception.Message),
            _ => (0, string.Empty),
        };

        if (status == 0)
        {
            return false;
        }

        httpContext.Response.StatusCode = status;
        var context = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = { Status = status, Title = title },
        };

        // Field and code let the web app show a translated message next to the field.
        if (exception is DentClinicHub.Domain.DomainValidationException { Field: { } field, Code: { } code })
        {
            context.ProblemDetails.Extensions["field"] = field;
            context.ProblemDetails.Extensions["code"] = code;
        }

        return await problemDetails.TryWriteAsync(context).ConfigureAwait(false);
    }
}
