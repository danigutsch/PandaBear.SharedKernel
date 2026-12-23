using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>The declarations that the consent package adds to the privacy catalog.</summary>
internal static class ConsentDeclarations
{
    /// <summary>Declares the consent cookie. An invalid setting falls back to the default, so the options validator reports it when the host starts.</summary>
    /// <param name="options">The settings the host configured.</param>
    /// <returns>The declaration.</returns>
    public static ProcessingDeclaration Consent(ConsentOptions options)
    {
        var name = ConsentOptionsValidator.IsCookieName(options.CookieName) ? options.CookieName : ConsentOptions.DefaultCookieName;
        var lifetime = ConsentOptionsValidator.IsLifetime(options.Lifetime) ? options.Lifetime : ConsentOptions.DefaultLifetime;
        return new ProcessingDeclaration(
            ConsentHostApplicationBuilderExtensions.FeatureName,
            "Remembers the visitor's choices about cookies and similar technologies.",
            ConsentCategory.StrictlyNecessary,
            [new CookieDeclaration(name, "Stores the version of the privacy declarations and the categories the visitor accepted.", ConsentCategory.StrictlyNecessary, lifetime)]);
    }
}
