using System.Net;

namespace AssetHub.Web.Services;

/*
 * A non-success response, already unpacked from it's ProblemDetail body so pages can show
 * Exception.Message directly in a snackbar.
 */
public sealed class ApiException : Exception
{
    public ApiException(
        HttpStatusCode statusCode,
        string message,
        string? errorCode = null,
        IReadOnlyDictionary<string, string[]>? validationErrors = null,
        string? correlationId = null)
        : base(message)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        ValidationErrors = validationErrors ?? new Dictionary<string, string[]>();
        CorrelationId = correlationId;
    }

    public HttpStatusCode StatusCode { get; }

    //The API's machine-readable code, e.g. "business_rule_violation".
    public string? ErrorCode { get; }

    //Field name to messages, populated for 400 responses.
    public IReadOnlyDictionary<string, string[]> ValidationErrors { get; }

    //Quote this when reporting a 500 - it ties back to the server-side log entry.
    public string? CorrelationId { get; }

    public bool IsValidationFailure => ValidationErrors.Count > 0;

    public bool IsConflict => StatusCode == HttpStatusCode.Conflict;

    public bool IsForbidden => StatusCode == HttpStatusCode.Forbidden;
}
