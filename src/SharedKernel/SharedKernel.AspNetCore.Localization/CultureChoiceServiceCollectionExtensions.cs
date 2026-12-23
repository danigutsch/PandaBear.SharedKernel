using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Localization;

/// <summary>Declares the remembered-choice cookie in the application's privacy catalog.</summary>
public static class CultureChoiceServiceCollectionExtensions
{
    private const string FeatureName = "Localization";

    /// <summary>
    /// Declares the cookie that <see cref="CulturePathRedirectExtensions.RememberCulture"/> writes and
    /// <see cref="CulturePathRedirectExtensions.UseCulturePathRedirect"/> reads as a strictly necessary, first-party session cookie
    /// that needs no consent (WP29 Opinion 04/2012, section 3.6: a language preference the visitor explicitly asked for, kept for the
    /// session). Call it only when the site has a language switch that calls <c>RememberCulture</c>; a site without one sets no cookie and
    /// declares nothing.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="cookieName">The name of the cookie, the one passed to <c>RememberCulture</c>.</param>
    /// <returns>The same service collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="services"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="cookieName"/> is blank or not a cookie name.</exception>
    public static IServiceCollection AddCultureChoiceCookie(
        this IServiceCollection services,
        string cookieName = CulturePathRedirectExtensions.DefaultCookieName)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(cookieName);

        return services.AddProcessingDeclaration(new ProcessingDeclaration(
            FeatureName,
            "Remembers the language the visitor chose.",
            ConsentCategory.StrictlyNecessary,
            [new CookieDeclaration(cookieName, "Holds the name of the culture the visitor chose in the language switch.", ConsentCategory.StrictlyNecessary, lifetime: null)]));
    }
}
