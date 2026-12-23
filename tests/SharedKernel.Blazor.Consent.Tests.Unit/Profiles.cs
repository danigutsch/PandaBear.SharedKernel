using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Operator profiles of invented operators.</summary>
internal static class Profiles
{
    /// <summary>Makes the profile of a small operator in one jurisdiction, without an officer, a representative or a transfer.</summary>
    /// <returns>The profile.</returns>
    public static OperatorProfile Small() => new()
    {
        LegalName = "Example Tours Ltd",
        PostalAddress = "1 Example Street, Exampletown",
        Email = "privacy@tours.example",
        Identification = { new IdentificationLine { Label = "Company number", Value = "12345" } },
        Regions = { "Brazil" },
        Regimes = { PrivacyRegime.Lgpd },
        SupervisoryAuthorities = { new SupervisoryAuthority { Name = "Example Authority", ComplaintAddress = new Uri("https://authority.example/complaints") } },
        LegalBases =
        {
            new LegalBasisStatement { Feature = "Antiforgery", Basis = LegalBasis.LegitimateInterests, Interest = "Keeping the site safe" },
            new LegalBasisStatement { Feature = "Consent", Basis = LegalBasis.LegalObligation },
            new LegalBasisStatement { Feature = "Counter", Basis = LegalBasis.Contract },
        },
        ServerLogRetention = TimeSpan.FromDays(30),
    };

    /// <summary>Makes the profile of a larger operator with an officer, a representative, two authorities, two regimes and transfers.</summary>
    /// <returns>The profile.</returns>
    public static OperatorProfile Large() => new()
    {
        LegalName = "Example Group plc",
        PostalAddress = "9 Sample Avenue, Sampleton",
        Email = "privacy@group.example",
        Identification =
        {
            new IdentificationLine { Label = "Tax number", Value = "T-1" },
            new IdentificationLine { Label = "Share capital", Value = "50000" },
        },
        Regions = { "Northland" },
        DataProtectionOfficer = new DataProtectionOfficer { Name = "Example Officer", Email = "officer@group.example" },
        Representative = new OperatorRepresentative { Name = "Example Representative Ltd", PostalAddress = "2 Other Street, Othertown", Email = "representative@group.example" },
        Regimes = { PrivacyRegime.Gdpr, PrivacyRegime.Lgpd },
        SupervisoryAuthorities =
        {
            new SupervisoryAuthority { Name = "First Authority", ComplaintAddress = new Uri("https://first.example/complaints"), Region = "Northland" },
            new SupervisoryAuthority { Name = "Second Authority", ComplaintAddress = new Uri("https://second.example/complaints"), Region = "Southland" },
        },
        LegalBases =
        {
            new LegalBasisStatement { Feature = "Antiforgery", Basis = LegalBasis.LegitimateInterests, Interest = "Keeping the site safe" },
            new LegalBasisStatement { Feature = "Consent", Basis = LegalBasis.LegalObligation },
        },
        ServerLogRetention = TimeSpan.FromDays(90),
        Retention = { new RetentionStatement { Label = "Booking requests", Period = TimeSpan.FromDays(365) } },
        Transfers =
        {
            new DataTransfer { Processor = "Stats Inc.", Safeguard = TransferSafeguard.StandardContractualClauses, CopyAddress = new Uri("https://group.example/clauses") },
            new DataTransfer { Region = "Southland", Safeguard = TransferSafeguard.AdequacyDecision },
        },
    };
}
