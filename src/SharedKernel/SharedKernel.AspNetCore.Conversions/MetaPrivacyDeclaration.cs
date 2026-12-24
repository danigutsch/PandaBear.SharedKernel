using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions;

/// <summary>What the Meta target declares in the privacy catalog: no cookie of its own, the data it sends and Meta as the processor.</summary>
internal static class MetaPrivacyDeclaration
{
    /// <summary>The feature name under which the target is declared.</summary>
    internal const string FeatureName = "Conversions: Meta";

    /// <summary>Creates the declaration.</summary>
    /// <returns>The declaration, in the category <see cref="ConsentCategory.Marketing"/>, which needs consent.</returns>
    public static ProcessingDeclaration Create() =>
        new(
            FeatureName,
            "Reports conversions such as purchases from the server to Meta for advertising measurement, matched to the visitor's browser through the Meta Pixel cookies.",
            ConsentCategory.Marketing,
            dataFlow: new DataFlowDeclaration(
            [
                "conversion event name and identifier",
                "conversion value and currency",
                "page address without query or fragment",
                "hashed e-mail address and phone number, when the visitor gave them",
                "Meta Pixel browser identifiers from the _fbp and _fbc cookies",
                "client address",
                "browser User-Agent",
            ],
            new ProcessorDeclaration(
                "Meta Platforms",
                "Outside the EU and Brazil: the United States and other countries where Meta operates",
                selfHosted: false,
                noticeLink: new Uri("https://www.facebook.com/privacy/policy/"))
            {
                Recipient = "Meta Platforms, Inc.",
            }));
}
