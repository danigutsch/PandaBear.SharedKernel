using SharedKernel.Privacy;

namespace SharedKernel.Testing.Web.Tests.Unit;

/// <summary>Builds the catalog that the tests check responses and snapshots against.</summary>
internal static class TestCatalogs
{
    /// <summary>Gets a catalog with a session cookie, a theme cookie and cookieless self-hosted analytics.</summary>
    public static PrivacyCatalog Site { get; } = new(
    [
        new ProcessingDeclaration(
            "Session",
            "Keeps the visitor signed in.",
            ConsentCategory.StrictlyNecessary,
            [new CookieDeclaration(".AspNetCore.Cookies", "The sign-in session.", ConsentCategory.StrictlyNecessary, isPrefix: true)]),
        new ProcessingDeclaration(
            "Theme",
            "Remembers the theme.",
            ConsentCategory.Functional,
            [new CookieDeclaration("theme", "The chosen theme.", ConsentCategory.Functional, TimeSpan.FromDays(30))]),
        new ProcessingDeclaration(
            "Analytics",
            "Counts page views.",
            ConsentCategory.Analytics,
            dataFlow: new DataFlowDeclaration(
                ["page path", "language"],
                new ProcessorDeclaration("Umami", "EU", selfHosted: true, new Uri("https://example.com/privacy")),
                TimeSpan.FromDays(365)),
            requiresConsent: false),
    ]);
}
