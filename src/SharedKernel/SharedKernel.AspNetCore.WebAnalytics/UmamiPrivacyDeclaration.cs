using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.WebAnalytics;

/// <summary>
/// What the Umami page-view target declares in the privacy catalog: no cookie and no other browser storage, the fields of a
/// <see cref="PageView"/> as the data sent, and a self-hosted processor, so it needs no consent.
/// </summary>
internal static class UmamiPrivacyDeclaration
{
    /// <summary>The feature name under which the page views are declared.</summary>
    internal const string FeatureName = "Web analytics";

    /// <summary>Creates the declaration of the Umami page-view target.</summary>
    /// <returns>The declaration, in the category <see cref="ConsentCategory.Analytics"/> with <see cref="ProcessingDeclaration.RequiresConsent"/> <see langword="false"/>.</returns>
    public static ProcessingDeclaration Create() =>
        new(
            FeatureName,
            "Counts page views on the operator's own Umami server, from the server, without a script or a cookie.",
            ConsentCategory.Analytics,
            dataFlow: new DataFlowDeclaration(
            [
                "page path and utm_* query values",
                "referring page on another site, without query or fragment",
                "first language tag of Accept-Language",
                "host name",
                "browser User-Agent",
                "client address shortened to its network",
            ],
            new ProcessorDeclaration("Umami (self-hosted)", "The operator's own server", selfHosted: true)),
            requiresConsent: false);
}
