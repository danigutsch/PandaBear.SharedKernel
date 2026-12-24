using System.Diagnostics.CodeAnalysis;
using System.Text;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using SharedKernel.BuildingBlocks;

namespace SharedKernel.AspNetCore.Localization;

/// <summary>
/// The endpoint of the visitor's explicit language switch: a form post that remembers the chosen culture for the browser session with
/// <see cref="CulturePathRedirectExtensions.RememberCulture" /> and leads to the same page in that culture.
/// </summary>
public static class CultureChoice
{
    /// <summary>The path below which each culture has its endpoint by default.</summary>
    public const string DefaultPrefix = "/language";

    /// <summary>
    /// Gets the address that a form posts to in order to choose a culture and return to a page, for the <c>formaction</c> of a button.
    /// The address has no path base; a site hosted under one puts <see cref="HttpRequest.PathBase" /> in front. For a page taken from the
    /// current request, use <see cref="AddressOrHome" />.
    /// </summary>
    /// <param name="culture">The chosen culture.</param>
    /// <param name="page">
    /// The page to return to without the path base: its URL-escaped path, with or without a culture segment, and its query, such as
    /// <c>/en/tours?page=2</c>.
    /// </param>
    /// <param name="prefix">The prefix that <see cref="MapCultureChoice" /> maps.</param>
    /// <returns>The address, such as <c>/language/pt?page=%2Fen%2Ftours%3Fpage%3D2</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture" />, <paramref name="page" /> or <paramref name="prefix" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="page" /> is not a URL-escaped local address, or <paramref name="prefix" /> is not a plain path.</exception>
    public static string Address(ContentCulture culture, string page, string prefix = DefaultPrefix)
    {
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(page);
        RequirePlainPath(prefix);
        if (!IsLocalPage(page))
        {
            throw new ArgumentException("The page must be a URL-escaped local address that starts with one '/'.", nameof(page));
        }

        return $"{prefix}/{culture.Value}?page={Uri.EscapeDataString(page)}";
    }

    /// <summary>
    /// Gets the address that <see cref="Address" /> gives, or the one that leads to the home page of the culture when the page is not a
    /// URL-escaped local address. It refuses no page, so a layout can pass the path and query of the current request, which the visitor
    /// controls.
    /// </summary>
    /// <param name="culture">The chosen culture.</param>
    /// <param name="page">The page to return to without the path base, as <see cref="Address" /> takes it, or any other text.</param>
    /// <param name="prefix">The prefix that <see cref="MapCultureChoice" /> maps.</param>
    /// <returns>The address, such as <c>/language/pt?page=%2F</c> for a page that is not a local address.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture" /> or <paramref name="prefix" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix" /> is not a plain path.</exception>
    public static string AddressOrHome(ContentCulture culture, string? page, string prefix = DefaultPrefix) =>
        Address(culture, PageOrHome(page), prefix);

    /// <summary>
    /// Maps <c>POST {prefix}/{culture}?page=...</c>, the only place that sets the culture cookie. A post from another site is refused
    /// with 400 and a culture that is not supported with 404, neither with a cookie. Otherwise the answer is a 302 to the page in the
    /// chosen culture, or to the home page of that culture when the page is missing or not an address of this site.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The cross-site check is the framework's <see cref="ICsrfProtection" /> (<c>Sec-Fetch-Site</c>, else <c>Origin</c>). It needs no
    /// token, so a page that shows the switch sets no antiforgery cookie and stays in shared caches. A client that sends neither header is
    /// not a browser and is let through.
    /// </para>
    /// <para>
    /// Declare the cookie with <see cref="CultureChoiceServiceCollectionExtensions.AddCultureChoiceCookie" />, and pass
    /// <paramref name="prefix" /> to the excluded prefixes of <see cref="CulturePathRedirectExtensions.UseCulturePathRedirect" />.
    /// </para>
    /// </remarks>
    /// <param name="endpoints">The route builder.</param>
    /// <param name="supportedCultures">The supported cultures.</param>
    /// <param name="prefix">The path below which each culture has its endpoint: literal segments that start with <c>/</c>.</param>
    /// <param name="cookieName">The name of the cookie.</param>
    /// <returns>The builder of the endpoint, for example to add rate limiting.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="endpoints" />, <paramref name="supportedCultures" /> or <paramref name="prefix" /> is <see langword="null" />.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix" /> is not a plain path or <paramref name="cookieName" /> is blank.</exception>
    /// <exception cref="InvalidOperationException">The host has no <see cref="ICsrfProtection" />, which <c>WebApplication.CreateBuilder</c> registers.</exception>
    public static IEndpointConventionBuilder MapCultureChoice(
        this IEndpointRouteBuilder endpoints,
        SupportedCultures supportedCultures,
        string prefix = DefaultPrefix,
        string cookieName = CulturePathRedirectExtensions.DefaultCookieName)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentNullException.ThrowIfNull(supportedCultures);
        RequirePlainPath(prefix);
        ArgumentException.ThrowIfNullOrWhiteSpace(cookieName);

        var crossSite = endpoints.ServiceProvider.GetRequiredService<ICsrfProtection>();
        return endpoints.MapPost(
            prefix + "/{culture}",
            async (HttpContext context) => await Choose(context, crossSite, supportedCultures, cookieName).ConfigureAwait(false));
    }

    private static async Task Choose(HttpContext context, ICsrfProtection crossSite, SupportedCultures supportedCultures, string cookieName)
    {
        var response = context.Response;
        response.Headers.CacheControl = "no-store";
        var origin = await crossSite.ValidateAsync(context).ConfigureAwait(false);
        if (!origin.IsAllowed)
        {
            response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        var requested = context.Request.RouteValues["culture"] as string;
        var chosen = supportedCultures.Cultures.FirstOrDefault(culture => string.Equals(culture.Value, requested, StringComparison.Ordinal));
        if (chosen is null)
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        response.RememberCulture(chosen, supportedCultures, cookieName);
        var page = context.Request.Query["page"].ToString();
        response.StatusCode = StatusCodes.Status302Found;
        response.Headers[HeaderNames.Location] = context.Request.PathBase.ToUriComponent() + Localize(PageOrHome(page), chosen, supportedCultures);
    }

    /// <summary>Puts a page under a culture, in place of the culture segment it has. The rest of the address stays escaped as it is.</summary>
    private static string Localize(string page, ContentCulture culture, SupportedCultures supportedCultures)
    {
        var end = page.IndexOfAny(['/', '?', '#'], 1);
        var segment = end < 0 ? page[1..] : page[1..end];
        if (supportedCultures.Cultures.Any(supported => string.Equals(supported.Value, segment, StringComparison.Ordinal)))
        {
            page = end < 0 ? "/" : page[end..];
        }

        return $"/{culture.Value}{(page[0] == '/' ? string.Empty : "/")}{page}";
    }

    private static string PageOrHome(string? page) => IsLocalPage(page) ? page : "/";

    private static bool IsLocalPage([NotNullWhen(true)] string? page) =>
        page is ['/', ..] && Ascii.IsValid(page) && RedirectHttpResult.IsLocalUrl(page);

    private static void RequirePlainPath(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (prefix is not ['/', _, ..]
            || prefix.Contains("//", StringComparison.Ordinal)
            || prefix[^1] == '/'
            || !prefix.All(static character => char.IsAsciiLetterOrDigit(character) || character is '/' or '-' or '_' or '.'))
        {
            throw new ArgumentException("The prefix must be a path of literal segments such as '/language', without a trailing '/'.", nameof(prefix));
        }
    }
}
