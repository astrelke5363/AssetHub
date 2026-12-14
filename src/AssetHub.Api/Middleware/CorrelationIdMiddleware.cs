using Serilog.Context;

namespace AssetHub.Api.Middleware;

/*
 * Gives every request a correlation id, echos it back on the response, and pushes it onto
 * the Serilog context so it appears on every log line written while handling that request.
 */
public sealed class CorrelationIdMiddleware
{
    public const string HeaderName= "X-Correlation-ID";

    //Key under which the id is stashed in the HttpContext.Items dictionary, so that it can be retrieved by other code handling the request.
    public const string ItemKey= "CorrelationId";

    private readonly RequestDelegate _next;

    public CorrelationIdMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveCorrelationId(context);

        context.Items[ItemKey] = correlationId;
        context.TraceIdentifier = correlationId;

        /*
         * Set on OnStarting rather than directly: by the time the response body is being
         * written the headers are already sent, and mutating them then throws.
         */
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = correlationId;
            return Task.CompletedTask;
        });

        using (LogContext.PushProperty(ItemKey, correlationId))
        {
            await _next(context);
        }   
    }

    /*
     * Honors a caller-supplied id so a trace can span services, but only when it is 
     * a reasonable length and contains only characters that are safe to log. Otherwise generates a new id.
     */
    private static string ResolveCorrelationId(HttpContext context)
    {
        if (context.Request.Headers.TryGetValue(HeaderName, out var supplied))
        {
            var candidate = supplied.ToString();

            if(candidate.Length is > 0 and <= 64 && candidate.All(IsAcceptable))
            {
                return candidate;
            }
        }
        return Guid.NewGuid().ToString("N");
    }

    private static bool IsAcceptable(char c) => char.IsAsciiLetterOrDigit(c) || c is '-' or '_';
}
