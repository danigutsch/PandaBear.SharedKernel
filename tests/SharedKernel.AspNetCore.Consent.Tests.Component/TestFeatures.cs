using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>The declarations of the features that the test sites add.</summary>
internal static class TestFeatures
{
    /// <summary>A declaration or name used by the tests.</summary>
    public const string ThemeCookie = "theme";

    /// <summary>A declaration or name used by the tests.</summary>
    public const string StatsCookie = "stats";

    /// <summary>A declaration or name used by the tests.</summary>
    public const string SessionCookie = "session";

    /// <summary>A declaration or name used by the tests.</summary>
    public static ProcessingDeclaration Session { get; } = new(
        "Session",
        "Keeps the visitor signed in.",
        ConsentCategory.StrictlyNecessary,
        [new CookieDeclaration(SessionCookie, "Keeps the visitor signed in.", ConsentCategory.StrictlyNecessary)]);

    /// <summary>A declaration or name used by the tests.</summary>
    public static ProcessingDeclaration Theme { get; } = new(
        "Theme",
        "Remembers the theme.",
        ConsentCategory.Functional,
        [new CookieDeclaration(ThemeCookie, "Remembers the chosen theme.", ConsentCategory.Functional, TimeSpan.FromDays(30))]);

    /// <summary>A declaration or name used by the tests.</summary>
    public static ProcessingDeclaration Stats { get; } = new(
        "Stats",
        "Counts visits.",
        ConsentCategory.Analytics,
        [new CookieDeclaration(StatsCookie, "Recognises returning visitors.", ConsentCategory.Analytics, TimeSpan.FromDays(30))]);

    /// <summary>A declaration or name used by the tests.</summary>
    public static ProcessingDeclaration[] ThemeAndStats { get; } = [Theme, Stats];
}
