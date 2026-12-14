using AssetHub.Api.Middleware;
using AssetHub.Contracts.Common;
using AssetHub.Domain.Exceptions;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace AssetHub.Api.ErrorHandling;

//Turns exceptions into RFC 9457 application/problem+json responses.
internal sealed class GlobalExceptionHandler : IExceptionHandler
{
    /// SQL Server error numbers for unique index violations.
    private static readonly int[] UniqueViolationNumbers = [2601, 2627];

    // SQL Server error number for foreign key violations.
    private const int ForeignKeyViolationNumber = 547;

    private readonly IProblemDetailsService _problemDetailsService;
    private readonly ILogger<GlobalExceptionHandler> _logger;

    public GlobalExceptionHandler(IProblemDetailsService problemDetailsService, ILogger<GlobalExceptionHandler> logger)
    {
        _problemDetailsService = problemDetailsService;
        _logger = logger;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var correlationId = httpContext.Items[CorrelationIdMiddleware.ItemKey] as string ?? httpContext.TraceIdentifier;
        var problem = Translate(exception, correlationId);

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        LogException(exception, problem, correlationId);

        return await _problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem
        });
    }

    private static ProblemDetails Translate(Exception exception, string correlationId) => exception switch
    {
        ValidationException validation => BuildValidationProblem(validation, correlationId),

        NotFoundException notFound => Build(StatusCodes.Status404NotFound, "Not Found", notFound.Message, notFound.ErrorCode, correlationId),

        DuplicateResourceException duplicate => Build(StatusCodes.Status409Conflict, "Conflict", duplicate.Message, duplicate.ErrorCode, correlationId),

        BusinessRuleViolationException rule => Build(StatusCodes.Status409Conflict, "Request conflicts with the current state", rule.Message, rule.ErrorCode, correlationId,
            extra: ("rule", rule.Rule)),

        ForbiddenOperationException forbidden => Build(StatusCodes.Status403Forbidden, "Forbidden", forbidden.Message, forbidden.ErrorCode, correlationId),

        InvalidCredentialsException unauthenticated => Build(StatusCodes.Status401Unauthorized, "Unauthorized", unauthenticated.Message, unauthenticated.ErrorCode, correlationId),

        /*
         * A unique index we did not check first, or lost a race on. Either way it is the user's
         * problem to resolve, not a server fault.
         */
        SqlException sql when UniqueViolationNumbers.Contains(sql.Number) => Build(StatusCodes.Status409Conflict, "Conflict", "That value is already in use. Reload the page and try again.", ApiErrorCodes.DuplicateResource, correlationId),

        SqlException sql when sql.Number == ForeignKeyViolationNumber => Build(StatusCodes.Status409Conflict, "Conflict", "That record is referenced by other data and cannot be changed or removed.", ApiErrorCodes.BusinessRuleViolation, correlationId),

        /*
         * Client went away or the request timed out. 499 is nginx's convention; nothing is
         * listening for the response either way.
         */
        OperationCanceledException => Build(499, "Client closed request", "The request was canceled.", "request_canceled", correlationId),

        _ => Build(StatusCodes.Status500InternalServerError, "an unexpected error occurred", $"Something went wrong. Quote correlation id {correlationId} when reporting this.", ApiErrorCodes.UnexpectedError, correlationId)
    };

    private static ProblemDetails BuildValidationProblem(ValidationException exception, string correlationId)
    {
        var errors = exception.Errors
            .GroupBy(e => e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());

        var problem = new ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "One or more validation errors occurred.",
            Type = "https://tools.ietf.org/html/rfc9110#section-15.5.1"
        };

        problem.Extensions["errorCode"] = ApiErrorCodes.ValidationFailed;
        problem.Extensions["correlationId"] = correlationId;
        return problem;
    }

    private static ProblemDetails Build(
        int status,
        string title,
        string detail,
        string errorCode,
        string correlationId,
        (string Key, object Value)? extra = null)
    {
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Type = $"https://httpstatuses.io/{status}"
        };
        problem.Extensions["errorCode"] = errorCode;
        problem.Extensions["correlationId"] = correlationId;
        if (extra is { } e)
        {
            problem.Extensions[e.Key] = e.Value;
        }
        return problem;
    }

    private void LogException(Exception exception, ProblemDetails problem, string correlationId)
    {
        var status = problem.Status ?? 500;

        if (status >= 500)
        {
            _logger.LogError(
                exception,
                "An unhandled exception for correlation {CorrelationId}: {Message}",
                correlationId, exception.Message);
        }
        else if (status == StatusCodes.Status401Unauthorized || status == StatusCodes.Status403Forbidden)
        {
            _logger.LogWarning(
                "Access denied ({Status}) for correlation {CorrelationId}: {Message}",
                status, correlationId, exception.Message);
        }
        else
        {
            /*
             * Expected outcomes. Logged at Information without a stack trace - a
             * check-out is not a fault, and stack traces here would drown the real errors.
             */
            _logger.LogInformation(
                "Request rejected with {Status} for correlation {CorrelationId}: {Message}",
                status, correlationId, exception.Message);
        }
    }
}
