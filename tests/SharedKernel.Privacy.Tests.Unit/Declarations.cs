namespace SharedKernel.Privacy.Tests.Unit;

/// <summary>Builds the declarations that the tests compare.</summary>
internal static class Declarations
{
    /// <summary>Declares a cookie of 30 days.</summary>
    public static CookieDeclaration Cookie(string name, ConsentCategory category = ConsentCategory.Functional, bool isPrefix = false) =>
        new(name, "A test cookie.", category, TimeSpan.FromDays(30), isPrefix: isPrefix);

    /// <summary>Declares a functional feature with the given cookies.</summary>
    public static ProcessingDeclaration Feature(string feature, params CookieDeclaration[] cookies) =>
        new(feature, $"{feature} purpose.", ConsentCategory.Functional, cookies);

    /// <summary>Declares cookieless analytics with a self-hosted processor.</summary>
    public static ProcessingDeclaration CookielessAnalytics(bool? requiresConsent = null) =>
        new(
            "Analytics",
            "Counts page views.",
            ConsentCategory.Analytics,
            dataFlow: new DataFlowDeclaration(["page path"], new ProcessorDeclaration("Umami", "EU", selfHosted: true)),
            requiresConsent: requiresConsent);

    /// <summary>Declares a feature with one value changed at a time, to check what the catalog version covers.</summary>
    public static ProcessingDeclaration Variant(
        string purpose = "purpose",
        ConsentCategory category = ConsentCategory.Analytics,
        string cookie = "c",
        ConsentCategory cookieCategory = ConsentCategory.Analytics,
        TimeSpan? lifetime = null,
        bool prefix = false,
        string key = "k",
        string data = "d",
        ProcessorDeclaration? declared = null,
        RetentionPeriod? retention = null) =>
        new(
            "Feature",
            purpose,
            category,
            [new CookieDeclaration(cookie, "cookie purpose", cookieCategory, lifetime, isPrefix: prefix)],
            [key],
            new DataFlowDeclaration([data], declared ?? new ProcessorDeclaration("Umami", "EU", selfHosted: true), retention));
}
