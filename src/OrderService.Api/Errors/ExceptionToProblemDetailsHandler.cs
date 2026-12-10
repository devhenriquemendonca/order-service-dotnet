using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using OrderService.Application.Common;
using OrderService.Domain.Common;

namespace OrderService.Api.Errors;

/// <summary>Translates application/domain exceptions into RFC 9457 problem details.</summary>
internal sealed class ExceptionToProblemDetailsHandler(IProblemDetailsService problemDetails) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var problem = exception switch
        {
            ValidationException validation => new ValidationProblemDetails(
                validation.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred.",
            },
            NotFoundException => Problem(StatusCodes.Status404NotFound, "Resource not found", exception.Message),
            ForbiddenException => Problem(StatusCodes.Status403Forbidden, "Forbidden", exception.Message),
            InvalidCredentialsException => Problem(StatusCodes.Status401Unauthorized, "Invalid credentials", exception.Message),
            DomainException domain => DomainProblem(domain),
            _ => null,
        };

        if (problem is null)
        {
            return false; // unexpected: let the default handler return a generic 500
        }

        httpContext.Response.StatusCode = problem.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private static ProblemDetails DomainProblem(DomainException exception)
    {
        var status = exception.Code switch
        {
            DomainErrors.InvalidStatusTransition or DomainErrors.InsufficientStock => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status422UnprocessableEntity,
        };

        var problem = Problem(status, "Business rule violated", exception.Message);
        problem.Extensions["code"] = exception.Code;
        return problem;
    }

    private static ProblemDetails Problem(int status, string title, string detail) =>
        new() { Status = status, Title = title, Detail = detail };
}