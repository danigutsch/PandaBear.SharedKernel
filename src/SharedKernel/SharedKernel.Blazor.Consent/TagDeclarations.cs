using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>What the Google tag and the Meta Pixel declare in the privacy catalog.</summary>
internal static class TagDeclarations
{
    /// <summary>The feature name of the Google tag.</summary>
    public const string GoogleFeature = "GoogleTag";
    /// <summary>The feature name of the Meta Pixel.</summary>
    public const string MetaFeature = "MetaPixel";

    private const string OutsideEuAndBrazil = "United States (outside the EU and Brazil)";
    private static readonly TimeSpan BrowserLimit = TimeSpan.FromDays(400);
    private static readonly TimeSpan NinetyDays = TimeSpan.FromDays(90);

    /// <summary>Declares Google Analytics.</summary>
    /// <returns>The declaration.</returns>
    public static ProcessingDeclaration GoogleAnalytics() => new(
        GoogleFeature,
        "Measures how the site is used with Google Analytics.",
        ConsentCategory.Analytics,
        [
            new CookieDeclaration("_ga", "Tells visitors apart to measure how the site is used.", ConsentCategory.Analytics, BrowserLimit),
            new CookieDeclaration("_ga_", "Keeps the session state of Google Analytics.", ConsentCategory.Analytics, BrowserLimit, isPrefix: true),
        ],
        dataFlow: new DataFlowDeclaration(["page address", "pseudonymous visitor identifier", "browser and device data", "approximate location"], Google()));

    /// <summary>Declares the ads signals of the Google tag.</summary>
    /// <returns>The declaration.</returns>
    public static ProcessingDeclaration GoogleAdsSignals() => new(
        GoogleFeature,
        "Measures and personalises advertising with the ads signals of the Google tag.",
        ConsentCategory.Marketing,
        [new CookieDeclaration("_gcl_au", "Measures how advertising leads to visits.", ConsentCategory.Marketing, NinetyDays)],
        dataFlow: new DataFlowDeclaration(["page address", "pseudonymous visitor identifier", "browser and device data", "advertising interactions"], Google()));

    /// <summary>Declares the Meta Pixel.</summary>
    /// <returns>The declaration.</returns>
    public static ProcessingDeclaration MetaPixel() => new(
        MetaFeature,
        "Measures and personalises advertising with the Meta Pixel.",
        ConsentCategory.Marketing,
        [
            new CookieDeclaration("_fbp", "Tells browsers apart to measure advertising on Meta.", ConsentCategory.Marketing, NinetyDays),
            new CookieDeclaration("_fbc", "Remembers the advertisement that led to the visit.", ConsentCategory.Marketing, NinetyDays),
        ],
        dataFlow: new DataFlowDeclaration(
            ["page address", "pseudonymous visitor identifier", "browser and device data", "page views and events"],
            new ProcessorDeclaration("Meta Platforms, Inc.", OutsideEuAndBrazil, selfHosted: false, new Uri("https://www.facebook.com/privacy/policy/"))));

    private static ProcessorDeclaration Google() =>
        new("Google LLC", OutsideEuAndBrazil, selfHosted: false, new Uri("https://policies.google.com/privacy"));
}
