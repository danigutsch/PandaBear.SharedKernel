using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace SharedKernel.HttpCaching.AspNetCore;

/// <summary>
/// Answers a conditional <c>GET</c> or <c>HEAD</c> with <c>304 Not Modified</c> when the client already holds the current
/// representation, so a read of an unchanged resource sends no body.
/// </summary>
public static class ConditionalGet
{
    /// <summary>
    /// Writes the <c>ETag</c> of the current representation and says whether the request's <c>If-None-Match</c> already names it.
    /// </summary>
    /// <remarks>
    /// The comparison is the weak comparison of RFC 9110, so a weak and a strong tag with the same opaque value match, and
    /// <c>*</c> matches any current representation. Only <c>GET</c> and <c>HEAD</c> can be answered with 304; any other method
    /// returns <see langword="false" />. A malformed <c>If-None-Match</c> never matches, so the client gets the full response.
    /// Set <c>Cache-Control</c> yourself: the right value depends on whether the response is public or per user. A 304 must carry
    /// the same <c>Cache-Control</c> as the 200 it replaces, so set it before returning either.
    /// </remarks>
    /// <param name="httpContext">The request and response.</param>
    /// <param name="current">The entity tag of the current representation.</param>
    /// <returns><see langword="true" /> when the endpoint should answer <c>304 Not Modified</c> with no body.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="httpContext" /> or <paramref name="current" /> is <see langword="null" />.</exception>
    public static bool IsNotModified(HttpContext httpContext, EntityTagHeaderValue current)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(current);

        httpContext.Response.GetTypedHeaders().ETag = current;
        if (!HttpMethods.IsGet(httpContext.Request.Method) && !HttpMethods.IsHead(httpContext.Request.Method))
        {
            return false;
        }

        var requested = httpContext.Request.GetTypedHeaders().IfNoneMatch;
        return requested.Any(candidate => candidate.Equals(EntityTagHeaderValue.Any) || current.Compare(candidate, useStrongComparison: false));
    }
}
