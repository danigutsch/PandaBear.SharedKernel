using System.Net.Mail;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// Checks an <see cref="OperatorProfile"/> when the host starts. A failure names the setting, never its value. A missing value is
/// accepted in Development only; an invalid one never is.
/// </summary>
internal sealed class OperatorProfileValidator(IHostEnvironment environment, IEnumerable<ProcessingDeclaration> declarations) : IValidateOptions<OperatorProfile>
{
    /// <inheritdoc />
    public ValidateOptionsResult Validate(string? name, OperatorProfile options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var missing = new List<string>();
        var invalid = new List<string>();
        CheckController(options, missing, invalid);
        CheckContacts(options, missing, invalid);
        CheckLists(options, missing, invalid);
        CheckTransfers(options, missing, invalid);
        CheckLegalBases(options, missing, invalid);

        var failures = environment.IsDevelopment() ? invalid : [.. missing, .. invalid];
        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private static void CheckController(OperatorProfile profile, List<string> missing, List<string> invalid)
    {
        Require(profile.LegalName, nameof(OperatorProfile.LegalName), missing);
        Require(profile.PostalAddress, nameof(OperatorProfile.PostalAddress), missing);
        RequireEmail(profile.Email, nameof(OperatorProfile.Email), missing, invalid);
        CheckPeriod(profile.ServerLogRetention, nameof(OperatorProfile.ServerLogRetention), invalid);
        RequireAny(profile.Regions, nameof(OperatorProfile.Regions), missing);
        RequireAny(profile.Regimes, nameof(OperatorProfile.Regimes), missing);
        RequireAny(profile.SupervisoryAuthorities, nameof(OperatorProfile.SupervisoryAuthorities), missing);
    }

    private static void CheckContacts(OperatorProfile profile, List<string> missing, List<string> invalid)
    {
        if (profile.DataProtectionOfficer is { } officer)
        {
            RequireEmail(officer.Email, $"{nameof(OperatorProfile.DataProtectionOfficer)}:{nameof(DataProtectionOfficer.Email)}", missing, invalid);
        }

        if (profile.Representative is { } representative)
        {
            const string Path = nameof(OperatorProfile.Representative);
            Require(representative.Name, $"{Path}:{nameof(OperatorRepresentative.Name)}", missing);
            Require(representative.PostalAddress, $"{Path}:{nameof(OperatorRepresentative.PostalAddress)}", missing);
            RequireEmail(representative.Email, $"{Path}:{nameof(OperatorRepresentative.Email)}", missing, invalid);
        }
    }

    private static void CheckLists(OperatorProfile profile, List<string> missing, List<string> invalid)
    {
        foreach (var (index, line) in profile.Identification.Index())
        {
            var path = $"{nameof(OperatorProfile.Identification)}:{index}";
            Require(line.Label, $"{path}:{nameof(IdentificationLine.Label)}", missing);
            Require(line.Value, $"{path}:{nameof(IdentificationLine.Value)}", missing);
        }

        foreach (var (index, authority) in profile.SupervisoryAuthorities.Index())
        {
            var path = $"{nameof(OperatorProfile.SupervisoryAuthorities)}:{index}";
            Require(authority.Name, $"{path}:{nameof(SupervisoryAuthority.Name)}", missing);
            Require(authority.ComplaintAddress?.OriginalString, $"{path}:{nameof(SupervisoryAuthority.ComplaintAddress)}", missing);
        }

        foreach (var (index, statement) in profile.Retention.Index())
        {
            var path = $"{nameof(OperatorProfile.Retention)}:{index}";
            Require(statement.Label, $"{path}:{nameof(RetentionStatement.Label)}", missing);
            Require(statement.Period?.ToString(), $"{path}:{nameof(RetentionStatement.Period)}", missing);
            CheckPeriod(statement.Period, $"{path}:{nameof(RetentionStatement.Period)}", invalid);
        }
    }

    private void CheckLegalBases(OperatorProfile profile, List<string> missing, List<string> invalid)
    {
        var features = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (index, statement) in profile.LegalBases.Index())
        {
            var path = $"{nameof(OperatorProfile.LegalBases)}:{index}";
            Require(statement.Feature, $"{path}:{nameof(LegalBasisStatement.Feature)}", missing);
            Require(statement.Basis?.ToString(), $"{path}:{nameof(LegalBasisStatement.Basis)}", missing);
            if (statement.Basis is LegalBasis.LegitimateInterests)
            {
                Require(statement.Interest, $"{path}:{nameof(LegalBasisStatement.Interest)}", missing);
            }

            if (statement.Feature is { } feature && !features.Add(feature))
            {
                invalid.Add($"{Full(path)}:{nameof(LegalBasisStatement.Feature)} must not repeat the feature of an earlier entry.");
            }
        }

        var uncovered = declarations
            .Where(declaration => !declaration.RequiresConsent && !features.Contains(declaration.Feature))
            .Select(static declaration => declaration.Feature)
            .Distinct(StringComparer.Ordinal);
        missing.AddRange(uncovered.Select(static feature =>
            $"{Full(nameof(OperatorProfile.LegalBases))} has no entry for the declared feature '{feature}', whose processing needs no consent."));
    }

    private void CheckTransfers(OperatorProfile profile, List<string> missing, List<string> invalid)
    {
        foreach (var (index, transfer) in profile.Transfers.Index())
        {
            var path = $"{nameof(OperatorProfile.Transfers)}:{index}";
            Require(transfer.Processor ?? transfer.Region, $"{path}:{nameof(DataTransfer.Processor)} or {nameof(DataTransfer.Region)}", missing);
            Require(transfer.Safeguard?.ToString(), $"{path}:{nameof(DataTransfer.Safeguard)}", missing);
            if (transfer is { Processor: not null, Region: not null })
            {
                invalid.Add($"{Full(path)} must name either a {nameof(DataTransfer.Processor)} or a {nameof(DataTransfer.Region)}, not both.");
            }
        }

        var uncovered = declarations
            .Select(static declaration => declaration.Processor)
            .OfType<ProcessorDeclaration>()
            .Where(processor => profile.IsTransfer(processor) && profile.FindTransfer(processor) is null)
            .Select(static processor => processor.Recipient)
            .Distinct(StringComparer.Ordinal);
        missing.AddRange(uncovered.Select(static processor =>
            $"{Full(nameof(OperatorProfile.Transfers))} has no entry for the declared processor '{processor}', whose region is not one of {Full(nameof(OperatorProfile.Regions))}."));
    }

    private static void Require(string? value, string path, List<string> missing)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            missing.Add($"{Full(path)} is required.");
        }
    }

    private static void RequireAny<T>(IList<T> items, string path, List<string> missing)
    {
        if (items.Count == 0)
        {
            missing.Add($"{Full(path)} needs at least one entry.");
        }
    }

    private static void RequireEmail(string? value, string path, List<string> missing, List<string> invalid)
    {
        Require(value, path, missing);
        if (!string.IsNullOrWhiteSpace(value) && !(MailAddress.TryCreate(value, out var address) && string.Equals(address.Address, value, StringComparison.Ordinal)))
        {
            invalid.Add($"{Full(path)} must be an e-mail address.");
        }
    }

    private static void CheckPeriod(RetentionPeriod? value, string path, List<string> invalid)
    {
        if (value is { IsPositive: false })
        {
            invalid.Add($"{Full(path)} must be greater than zero.");
        }
    }

    private static string Full(string path) => $"{OperatorProfile.SectionName}:{path}";
}
