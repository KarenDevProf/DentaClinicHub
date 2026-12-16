using DentaClinicHub.Application.Common;
using DentaClinicHub.Domain.Scheduling;
using DentaClinicHub.Infrastructure.Persistence;
using DentaClinicHub.SharedKernel;
using Microsoft.AspNetCore.Diagnostics;

namespace DentaClinicHub.Api.Infrastructure;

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
            DentaClinicHub.Domain.DomainValidationException => (StatusCodes.Status400BadRequest, exception.Message),
            SlotUnavailableException => (StatusCodes.Status409Conflict, "The time slot is not available"),
            Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "The record was changed by someone else"),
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
        if (exception is DentaClinicHub.Domain.DomainValidationException { Field: { } field, Code: { } code })
        {
            context.ProblemDetails.Extensions["field"] = field;
            context.ProblemDetails.Extensions["code"] = code;
        }

        // Booking conflict (spec 13): a stable code and the reason, so the calendar can explain it.
        if (exception is SlotUnavailableException slot)
        {
            context.ProblemDetails.Extensions["code"] = SlotUnavailableException.Code;
            context.ProblemDetails.Extensions["reason"] = slot.Reason;
        }

        if (exception is Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            context.ProblemDetails.Extensions["code"] = "CONCURRENT_CHANGE";
        }

        return await problemDetails.TryWriteAsync(context).ConfigureAwait(false);
    }
}
