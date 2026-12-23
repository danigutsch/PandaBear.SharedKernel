using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Authentication.Bff;

/// <summary>The cookies of a browser session that signs in through OpenID Connect, as the privacy catalog lists them.</summary>
internal static class BffSessionDeclaration
{
    private const string CookieNamePrefix = ".AspNetCore.";
    private const string CorrelationCookiePrefix = ".AspNetCore.Correlation.";
    private const string NonceCookiePrefix = ".AspNetCore.OpenIdConnect.Nonce.";

    /// <summary>The feature name under which the session is declared.</summary>
    public const string FeatureName = "Backend-for-frontend session";

    /// <summary>The default lifetime of the correlation and nonce cookies of a sign-in, which is the remote authentication timeout.</summary>
    private static readonly TimeSpan SignInCookieLifetime = TimeSpan.FromMinutes(15);

    /// <summary>Creates the declaration of the session cookie of a cookie scheme and the cookies of the OpenID Connect sign-in.</summary>
    /// <param name="cookieScheme">The cookie scheme that holds the session; blank falls back to the default scheme, so the options check reports it.</param>
    /// <returns>The declaration, strictly necessary and first-party.</returns>
    public static ProcessingDeclaration Create(string? cookieScheme) =>
        new(
            FeatureName,
            "Keeps the visitor signed in and completes the sign-in with the identity provider.",
            ConsentCategory.StrictlyNecessary,
            [
                new CookieDeclaration(
                    CookieNamePrefix + (string.IsNullOrWhiteSpace(cookieScheme) ? Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme : cookieScheme),
                    "Holds the sign-in session, or the identifier of the server-side ticket, in chunks when it is large.",
                    ConsentCategory.StrictlyNecessary,
                    isPrefix: true),
                new CookieDeclaration(CorrelationCookiePrefix, "Ties a sign-in answer to the browser that started it.", ConsentCategory.StrictlyNecessary, SignInCookieLifetime, isPrefix: true),
                new CookieDeclaration(NonceCookiePrefix, "Protects the sign-in against a replayed identity token.", ConsentCategory.StrictlyNecessary, SignInCookieLifetime, isPrefix: true),
            ]);
}
