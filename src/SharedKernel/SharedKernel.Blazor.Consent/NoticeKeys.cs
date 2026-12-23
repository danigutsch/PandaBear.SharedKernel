using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent;

/// <summary>The keys of the words of the privacy notice, which <see cref="ConsentTexts" /> resolves.</summary>
internal static class NoticeKeys
{
    /// <summary>The key of the text Notice.NotConfigured.</summary>
    public const string NotConfigured = "Notice.NotConfigured";
    /// <summary>The key of the text Notice.Name.</summary>
    public const string Name = "Notice.Name";
    /// <summary>The key of the text Notice.PostalAddress.</summary>
    public const string PostalAddress = "Notice.PostalAddress";
    /// <summary>The key of the text Notice.Email.</summary>
    public const string Email = "Notice.Email";
    /// <summary>The key of the text Notice.Controller.Title.</summary>
    public const string ControllerTitle = "Notice.Controller.Title";
    /// <summary>The key of the text Notice.Controller.Description.</summary>
    public const string ControllerDescription = "Notice.Controller.Description";
    /// <summary>The key of the text Notice.Officer.Title.</summary>
    public const string OfficerTitle = "Notice.Officer.Title";
    /// <summary>The key of the text Notice.Officer.Description.</summary>
    public const string OfficerDescription = "Notice.Officer.Description";
    /// <summary>The key of the text Notice.Representative.Title.</summary>
    public const string RepresentativeTitle = "Notice.Representative.Title";
    /// <summary>The key of the text Notice.Representative.Description.</summary>
    public const string RepresentativeDescription = "Notice.Representative.Description";
    /// <summary>The key of the text Notice.Processing.Title.</summary>
    public const string ProcessingTitle = "Notice.Processing.Title";
    /// <summary>The key of the text Notice.Processing.None.</summary>
    public const string ProcessingNone = "Notice.Processing.None";
    /// <summary>The key of the text Notice.Processing.Data.</summary>
    public const string ProcessingData = "Notice.Processing.Data";
    /// <summary>The key of the text Notice.Processing.Browser.</summary>
    public const string ProcessingBrowser = "Notice.Processing.Browser";
    /// <summary>The key of the text Notice.Processing.Basis.</summary>
    public const string ProcessingBasis = "Notice.Processing.Basis";
    /// <summary>The key of the text Notice.Processing.Consent.</summary>
    public const string ProcessingConsent = "Notice.Processing.Consent";
    /// <summary>The key of the text Notice.Processing.Interest.</summary>
    public const string ProcessingInterest = "Notice.Processing.Interest";
    /// <summary>The key of the text Notice.Processing.Recipient.</summary>
    public const string ProcessingRecipient = "Notice.Processing.Recipient";
    /// <summary>The key of the text Notice.Processing.Retention.</summary>
    public const string ProcessingRetention = "Notice.Processing.Retention";
    /// <summary>The key of the text Notice.Recipients.Title.</summary>
    public const string RecipientsTitle = "Notice.Recipients.Title";
    /// <summary>The key of the text Notice.Recipients.Description.</summary>
    public const string RecipientsDescription = "Notice.Recipients.Description";
    /// <summary>The key of the text Notice.Recipients.None.</summary>
    public const string RecipientsNone = "Notice.Recipients.None";
    /// <summary>The key of the text Notice.Transfers.Title.</summary>
    public const string TransfersTitle = "Notice.Transfers.Title";
    /// <summary>The key of the text Notice.Transfers.Description.</summary>
    public const string TransfersDescription = "Notice.Transfers.Description";
    /// <summary>The key of the text Notice.Transfers.Copy.</summary>
    public const string TransfersCopy = "Notice.Transfers.Copy";
    /// <summary>The key of the text Notice.Retention.Title.</summary>
    public const string RetentionTitle = "Notice.Retention.Title";
    /// <summary>The key of the text Notice.Retention.ServerLogs.</summary>
    public const string RetentionServerLogs = "Notice.Retention.ServerLogs";
    /// <summary>The key of the text Notice.Rights.Title.</summary>
    public const string RightsTitle = "Notice.Rights.Title";
    /// <summary>The key of the text Notice.Rights.Contact.</summary>
    public const string RightsContact = "Notice.Rights.Contact";
    /// <summary>The key of the text Notice.Withdrawal.Title.</summary>
    public const string WithdrawalTitle = "Notice.Withdrawal.Title";
    /// <summary>The key of the text Notice.Withdrawal.Description.</summary>
    public const string WithdrawalDescription = "Notice.Withdrawal.Description";
    /// <summary>The key of the text Notice.Withdrawal.Link.</summary>
    public const string WithdrawalLink = "Notice.Withdrawal.Link";
    /// <summary>The key of the text Notice.Authorities.Title.</summary>
    public const string AuthoritiesTitle = "Notice.Authorities.Title";
    /// <summary>The key of the text Notice.Authorities.Description.</summary>
    public const string AuthoritiesDescription = "Notice.Authorities.Description";

    private static readonly string[] GdprRights = ["Access", "Rectification", "Erasure", "Restriction", "Notification", "Portability", "Objection", "AutomatedDecisions"];

    private static readonly string[] LgpdRights =
    [
        "Confirmation", "Access", "Correction", "Anonymisation", "Portability", "Deletion", "Sharing", "Refusal", "Revocation", "Petition", "Opposition",
    ];

    /// <summary>Gets every key of the notice.</summary>
    public static IReadOnlyList<string> All { get; } =
    [
        NotConfigured, Name, PostalAddress, Email, ControllerTitle, ControllerDescription, OfficerTitle, OfficerDescription,
        RepresentativeTitle, RepresentativeDescription, ProcessingTitle, ProcessingNone, ProcessingData, ProcessingBrowser,
        ProcessingBasis, ProcessingConsent, ProcessingInterest, ProcessingRecipient, ProcessingRetention, RecipientsTitle,
        RecipientsDescription, RecipientsNone, TransfersTitle, TransfersDescription, TransfersCopy, RetentionTitle,
        RetentionServerLogs, RightsTitle, RightsContact, WithdrawalTitle, WithdrawalDescription, WithdrawalLink, AuthoritiesTitle,
        AuthoritiesDescription,
        .. Enum.GetValues<LegalBasis>().Select(Basis),
        .. Enum.GetValues<TransferSafeguard>().Select(Safeguard),
        .. Enum.GetValues<PrivacyRegime>().SelectMany(static regime => Rights(regime).Prepend(RegimeName(regime))),
    ];

    /// <summary>Gets the key of the name of a legal basis.</summary>
    /// <param name="basis">The basis.</param>
    /// <returns>The key.</returns>
    public static string Basis(LegalBasis basis) => "LegalBasis." + basis;

    /// <summary>Gets the key of the name of a safeguard.</summary>
    /// <param name="safeguard">The safeguard.</param>
    /// <returns>The key.</returns>
    public static string Safeguard(TransferSafeguard safeguard) => "Safeguard." + safeguard;

    /// <summary>Gets the key of the name of a regime.</summary>
    /// <param name="regime">The regime.</param>
    /// <returns>The key.</returns>
    public static string RegimeName(PrivacyRegime regime) => $"Regime.{regime}.Name";

    /// <summary>Gets the keys of the rights that a regime names, in the order of its articles: GDPR Art. 15 to 22, LGPD Art. 18.</summary>
    /// <param name="regime">The regime.</param>
    /// <returns>The keys.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="regime" /> has no list of rights.</exception>
    public static IEnumerable<string> Rights(PrivacyRegime regime)
    {
        var names = regime switch
        {
            PrivacyRegime.Gdpr => GdprRights,
            PrivacyRegime.Lgpd => LgpdRights,
            _ => throw new ArgumentOutOfRangeException(nameof(regime), "The regime has no list of rights."),
        };
        return names.Select(name => $"Regime.{regime}.Right.{name}");
    }
}
