using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;
using Microsoft.Net.Http.Headers;

namespace SharedKernel.ServiceDefaults;

/// <summary>
/// Answers <c>503 Service Unavailable</c> to the requests <see cref="StoppingRefusal"/> names once the application is stopping, and
/// passes every other request on untouched.
/// </summary>
/// <remarks>
/// The host signals <c>ApplicationStopping</c> before it stops the server, so the server still accepts connections while the stopping
/// callbacks run. A connection that is accepted in that window was not there when those callbacks closed the long-lived connections,
/// and it keeps the server from stopping until the host's shutdown timeout aborts it.
/// </remarks>
internal static class StoppingRefusalMiddleware
{
    private const string NegotiateSuffix = "/negotiate";
    private const string EventStreamMediaType = "text/event-stream";
    private const string NoStore = "no-store";
    private const string Close = "close";

    /// <summary>Creates the middleware in front of the rest of the pipeline.</summary>
    /// <param name="next">The rest of the pipeline.</param>
    /// <param name="refusal">What to refuse; never <see cref="StoppingRefusal.None"/>.</param>
    /// <param name="stopping">The token the host cancels when the application starts to stop.</param>
    /// <returns>The middleware.</returns>
    public static RequestDelegate Create(RequestDelegate next, StoppingRefusal refusal, CancellationToken stopping)
    {
        var everyRequest = refusal == StoppingRefusal.AllRequests;
        return async context =>
        {
            if (stopping.IsCancellationRequested && (everyRequest || StartsConnection(context.Request)))
            {
                Refuse(context);
                return;
            }

            await next(context).ConfigureAwait(false);
        };
    }

    private static bool StartsConnection(HttpRequest request) =>
        request.Headers.ContainsKey(HeaderNames.Upgrade)
        || HttpMethods.IsConnect(request.Method)
        || (HttpMethods.IsPost(request.Method) && request.Path.Value is { } path && path.EndsWith(NegotiateSuffix, StringComparison.OrdinalIgnoreCase))
        || AcceptsEventStream(request.Headers.Accept);

    private static bool AcceptsEventStream(StringValues accept)
    {
        foreach (var value in accept)
        {
            if (value is not null && value.Contains(EventStreamMediaType, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static void Refuse(HttpContext context)
    {
        var response = context.Response;
        response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        response.Headers.CacheControl = NoStore;

        // WHY: HTTP/2 and HTTP/3 forbid the Connection header; the server removes it there and logs that it did.
        var protocol = context.Request.Protocol;
        if (HttpProtocol.IsHttp11(protocol) || HttpProtocol.IsHttp10(protocol))
        {
            response.Headers.Connection = Close;
        }
    }
}
