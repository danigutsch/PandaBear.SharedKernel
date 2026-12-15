using Microsoft.AspNetCore.Http;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>Builds requests for the conditional read tests.</summary>
internal static class ConditionalRequests
{
    /// <summary>Creates a context for a request.</summary>
    /// <param name="method">The HTTP method.</param>
    /// <param name="ifNoneMatch">The If-None-Match header value, or <see langword="null" /> to send none.</param>
    /// <returns>The context.</returns>
    internal static DefaultHttpContext Create(string method, string? ifNoneMatch)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        if (ifNoneMatch is not null)
        {
            context.Request.Headers.IfNoneMatch = ifNoneMatch;
        }

        return context;
    }
}
