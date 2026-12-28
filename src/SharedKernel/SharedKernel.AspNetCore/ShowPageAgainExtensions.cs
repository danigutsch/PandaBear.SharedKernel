using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Endpoints;
using Microsoft.AspNetCore.Http;

namespace SharedKernel.AspNetCore;

/// <summary>Shows a statically rendered page again when its form was posted after the page went stale.</summary>
public static class ShowPageAgainExtensions
{
    /// <summary>
    /// Turns the empty 400 that a Razor component page gives to a stale form post, such as one whose antiforgery token expired or whose
    /// form is no longer on the page, into a 303 to the same path and query, so the browser gets the page as it is now.
    /// </summary>
    /// <remarks>
    /// The post is never run. Only a POST with a form body to a Razor component endpoint whose 400 has no body is changed; every other
    /// answer, such as the 400 of an API endpoint or a 400 with a body, stays as it is. The redirect goes to the path base, path and
    /// query of the request and never to another site: a path that a browser would read as another host keeps its 400. Call it after the
    /// exception handler and the status-code pages, so it changes the answer before they see it.
    /// </remarks>
    /// <param name="app">The application builder.</param>
    /// <returns>The same application builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="app"/> is <see langword="null"/>.</exception>
    public static IApplicationBuilder UseShowPageAgain(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Use(static async (context, next) =>
        {
            await next(context).ConfigureAwait(false);
            if (IsStaleFormPost(context) && LocalTarget(context.Request) is { } target)
            {
                context.Response.StatusCode = StatusCodes.Status303SeeOther;
                context.Response.Headers.Location = target;
            }
        });
    }

    private static bool IsStaleFormPost(HttpContext context) =>
        !context.Response.HasStarted
        && context.Response.StatusCode == StatusCodes.Status400BadRequest
        && HttpMethods.IsPost(context.Request.Method)
        && HasFormBody(context.Request)
        && context.GetEndpoint()?.Metadata.GetMetadata<ComponentTypeMetadata>() is not null;

    // WHY: HttpRequest.HasFormContentType throws after a failed antiforgery validation, which is one of the answers to change.
    private static bool HasFormBody(HttpRequest request) =>
        MediaTypeHeaderValue.TryParse(request.ContentType, out var contentType)
        && (string.Equals(contentType.MediaType, "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase)
            || string.Equals(contentType.MediaType, "multipart/form-data", StringComparison.OrdinalIgnoreCase));

    private static string? LocalTarget(HttpRequest request)
    {
        var target = request.PathBase.ToUriComponent() + request.Path.ToUriComponent() + request.QueryString.ToUriComponent();
        return target is ['/', ..] and not ['/', '/' or '\\', ..] ? target : null;
    }
}
