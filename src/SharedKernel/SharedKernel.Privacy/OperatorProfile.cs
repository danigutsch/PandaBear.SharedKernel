using System.Globalization;

namespace SharedKernel.Privacy;

/// <summary>
/// The facts about the operator of a site that a privacy notice states and that the <see cref="PrivacyCatalog"/> cannot know: who the
/// controller is, which regimes apply, who takes complaints, how long data is kept and what safeguards a transfer. A deployment
/// supplies them as settings, so no application holds them in code.
/// </summary>
public sealed class OperatorProfile
{
    /// <summary>The configuration section that holds the profile.</summary>
    public const string SectionName = "OperatorProfile";

    /// <summary>Gets or sets the legal name of the controller.</summary>
    public string? LegalName { get; set; }

    /// <summary>Gets or sets the postal address of the controller; line breaks are kept.</summary>
    public string? PostalAddress { get; set; }

    /// <summary>Gets or sets the e-mail address that answers privacy requests.</summary>
    public string? Email { get; set; }

    /// <summary>Gets the lines that identify the controller, in the order the notice shows them.</summary>
    public IList<IdentificationLine> Identification { get; } = [];

    /// <summary>
    /// Gets the regions where a processor is no transfer, spelled as <see cref="ProcessorDeclaration.Region"/> and compared without
    /// regard to case.
    /// </summary>
    public IList<string> Regions { get; } = [];

    /// <summary>Gets or sets the data protection officer, or <see langword="null"/> when there is none.</summary>
    public DataProtectionOfficer? DataProtectionOfficer { get; set; }

    /// <summary>Gets or sets the representative, or <see langword="null"/> when there is none.</summary>
    public OperatorRepresentative? Representative { get; set; }

    /// <summary>Gets the authorities a visitor can complain to.</summary>
    public IList<SupervisoryAuthority> SupervisoryAuthorities { get; } = [];

    /// <summary>Gets the regimes whose rights the notice lists.</summary>
    public IList<PrivacyRegime> Regimes { get; } = [];

    /// <summary>Gets the legal bases of the features whose processing needs no consent.</summary>
    public IList<LegalBasisStatement> LegalBases { get; } = [];

    /// <summary>Gets or sets how long server logs are kept, or <see langword="null"/> when the notice says nothing about server logs.</summary>
    public RetentionPeriod? ServerLogRetention { get; set; }

    /// <summary>Gets the retention of other data that no declaration covers.</summary>
    public IList<RetentionStatement> Retention { get; } = [];

    /// <summary>Gets the safeguards of transfers to other regions.</summary>
    public IList<DataTransfer> Transfers { get; } = [];

    /// <summary>Gets the complete profile of each culture whose texts differ, by culture name such as <c>pt-BR</c> or <c>pt</c>.</summary>
    public IDictionary<string, OperatorProfile> Localized { get; } = new Dictionary<string, OperatorProfile>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Gets the profile in the texts of a culture: that of the culture, else of its nearest parent, else this one.</summary>
    /// <param name="culture">The culture, such as <see cref="CultureInfo.CurrentUICulture"/>.</param>
    /// <returns>The profile.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
    public OperatorProfile For(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);

        for (var current = culture; current.Name.Length > 0; current = current.Parent)
        {
            if (Localized.TryGetValue(current.Name, out var profile))
            {
                return profile;
            }
        }

        return this;
    }

    /// <summary>Finds the configured legal basis of a feature.</summary>
    /// <param name="feature">The feature, compared with <see cref="LegalBasisStatement.Feature"/> without regard to case.</param>
    /// <returns>The statement, or <see langword="null"/> when none is configured.</returns>
    /// <exception cref="ArgumentException"><paramref name="feature"/> is blank.</exception>
    public LegalBasisStatement? FindLegalBasis(string feature)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(feature);

        return LegalBases.FirstOrDefault(statement => string.Equals(statement.Feature, feature, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Tells whether data that a processor receives leaves the <see cref="Regions"/>.</summary>
    /// <param name="processor">The processor.</param>
    /// <returns><see langword="true"/> when the processor is not self-hosted and its region is not one of <see cref="Regions"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="processor"/> is <see langword="null"/>.</exception>
    public bool IsTransfer(ProcessorDeclaration processor)
    {
        ArgumentNullException.ThrowIfNull(processor);

        return !processor.SelfHosted && !Regions.Contains(processor.Region, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Finds the configured transfer of a processor: the one that names the processor as declared, else the one that names its recipient, else the one that names its region.</summary>
    /// <param name="processor">The processor.</param>
    /// <returns>The transfer, or <see langword="null"/> when none is configured.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="processor"/> is <see langword="null"/>.</exception>
    public DataTransfer? FindTransfer(ProcessorDeclaration processor)
    {
        ArgumentNullException.ThrowIfNull(processor);

        return Transfers.FirstOrDefault(transfer => string.Equals(transfer.Processor, processor.Name, StringComparison.OrdinalIgnoreCase))
            ?? Transfers.FirstOrDefault(transfer => string.Equals(transfer.Processor, processor.Recipient, StringComparison.OrdinalIgnoreCase))
            ?? Transfers.FirstOrDefault(transfer => string.Equals(transfer.Region, processor.Region, StringComparison.OrdinalIgnoreCase));
    }
}
