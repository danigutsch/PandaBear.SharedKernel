using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Declarations of features that need consent, as the catalog of a site would hold them.</summary>
internal static class Features
{
    /// <summary>Gets a feature that measures visits.</summary>
    public static ProcessingDeclaration Analytics { get; } = new(
        "Statistics",
        "Counts visits.",
        ConsentCategory.Analytics,
        [new CookieDeclaration("_stats", "Tells visits apart.", ConsentCategory.Analytics, TimeSpan.FromDays(30))],
        dataFlow: new DataFlowDeclaration(
            ["page path", "browser"],
            new ProcessorDeclaration("Stats Inc.", "Brazil", selfHosted: false, new Uri("https://stats.example/privacy")),
            TimeSpan.FromHours(2)));

    /// <summary>Gets a feature that advertises.</summary>
    public static ProcessingDeclaration Marketing { get; } = new(
        "Ads",
        "Shows advertisements.",
        ConsentCategory.Marketing,
        [new CookieDeclaration("_ads", "Remembers advertisements.", ConsentCategory.Marketing, TimeSpan.FromMinutes(45), firstParty: false)]);

    /// <summary>Gets a feature that remembers a preference.</summary>
    public static ProcessingDeclaration Functional { get; } = new(
        "Theme",
        "Remembers the colour scheme.",
        ConsentCategory.Functional,
        [new CookieDeclaration("theme", "Colour scheme.", ConsentCategory.Functional)]);

    /// <summary>Gets a feature that needs no consent because its self-hosted processor stores nothing in the browser.</summary>
    public static ProcessingDeclaration SelfHostedCounter { get; } = SelfHostedCounterKept(null);

    /// <summary>Gets the feature of <see cref="SelfHostedCounter"/> with a stated retention.</summary>
    /// <param name="retention">How long the counts are kept, or <see langword="null"/> for no statement.</param>
    /// <returns>The declaration.</returns>
    public static ProcessingDeclaration SelfHostedCounterKept(RetentionPeriod? retention) => new(
        "Counter",
        "Counts pages.",
        ConsentCategory.Analytics,
        dataFlow: new DataFlowDeclaration(processor: new ProcessorDeclaration("Our server", "Brazil", selfHosted: true), retention: retention),
        requiresConsent: false);
}
