using Microsoft.AspNetCore.Http;
using SharedKernel.AspNetCore.Consent;

namespace SharedKernel.Blazor.Consent;

/// <summary>What the forms of the banner and the preferences post: where to, the address to come back to, and what is shown.</summary>
internal static class ConsentForm
{
    /// <summary>The form field that carries the chosen categories.</summary>
    public const string CategoriesField = "categories";
    /// <summary>The form field that carries the address to come back to.</summary>
    public const string ReturnUrlField = "returnUrl";

    /// <summary>Gets the address of a consent endpoint.</summary>
    /// <param name="context">The request.</param>
    /// <param name="options">The consent settings.</param>
    /// <param name="endpoint">The endpoint, <c>accept</c>, <c>reject</c> or <c>save</c>.</param>
    /// <returns>The path, with the path base.</returns>
    public static string Action(HttpContext context, ConsentOptions options, string endpoint) =>
        context.Request.PathBase.ToUriComponent() + options.EndpointPrefix + "/" + endpoint;

    /// <summary>Gets the local path and query of the request, which the endpoint redirects back to.</summary>
    /// <param name="context">The request.</param>
    /// <returns>The path and query.</returns>
    public static string ReturnUrl(HttpContext context)
    {
        var path = context.Request.Path.HasValue ? context.Request.Path.Value! : "/";
        return path + context.Request.QueryString.ToUriComponent();
    }

    /// <summary>Requires the cascading HTTP context.</summary>
    /// <param name="context">The cascading value, or <see langword="null" />.</param>
    /// <param name="component">The name of the component.</param>
    /// <returns>The context.</returns>
    /// <exception cref="InvalidOperationException">There is no context.</exception>
    public static HttpContext Require(HttpContext? context, string component) =>
        context ?? throw new InvalidOperationException($"{component} renders on the server with static rendering and needs the cascading HttpContext; it cannot render in an interactive circuit.");
}
