using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>What the Google Analytics 4 target declares in the privacy catalog: no cookie of its own, the data it sends and Google as the processor.</summary>
internal static class Ga4PrivacyDeclaration
{
    /// <summary>The feature name under which the target is declared.</summary>
    internal const string FeatureName = "Conversions: Google Analytics";

    /// <summary>Creates the declaration.</summary>
    /// <returns>The declaration, in the category <see cref="ConsentCategory.Analytics"/>, which needs consent.</returns>
    public static ProcessingDeclaration Create() =>
        new(
            FeatureName,
            "Reports conversions such as purchases from the server to Google Analytics, joined to the visitor's browser through the _ga cookie that the Google tag sets.",
            ConsentCategory.Analytics,
            dataFlow: new DataFlowDeclaration(
            [
                "conversion event name and identifier",
                "conversion value and currency",
                "Google Analytics client identifier from the _ga cookie",
                "advertising consent signals (ad_user_data, ad_personalization)",
                "SHA-256 hashes of the e-mail address and phone number, only when the visitor gave them and consented to marketing",
            ],
            new ProcessorDeclaration(
                "Google Analytics (Google LLC)",
                "Outside the EU and Brazil: the United States and other countries where Google operates",
                selfHosted: false,
                noticeLink: new Uri("https://policies.google.com/privacy"))
            {
                Recipient = "Google LLC",
            }));
}
