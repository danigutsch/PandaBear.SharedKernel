using SharedKernel.Privacy;

namespace SharedKernel;

/// <summary>
/// The declaration of the antiforgery cookie family. This source file is linked into each package that needs the cookie, so they all
/// register the same declaration, which <c>AddProcessingDeclaration</c> then registers once.
/// </summary>
internal static class AntiforgeryCookieDeclaration
{
    private const string CookiePrefix = ".AspNetCore.Antiforgery.";

    /// <summary>Creates the declaration of the antiforgery cookie that the form posts of an application need.</summary>
    /// <returns>The declaration, strictly necessary and first-party.</returns>
    public static ProcessingDeclaration Create() =>
        new(
            "Antiforgery",
            "Protects forms against requests that another site sends in the visitor's name.",
            ConsentCategory.StrictlyNecessary,
            [new CookieDeclaration(CookiePrefix, "Holds the antiforgery token of the visitor's browser session.", ConsentCategory.StrictlyNecessary, firstParty: true, isPrefix: true)]);
}
