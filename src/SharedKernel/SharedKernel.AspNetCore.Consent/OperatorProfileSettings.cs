using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>
/// Reads an <see cref="OperatorProfile"/> from configuration. A blank value is read as missing. A value that cannot be read as its type
/// is collected, so one failure names every such setting and none of their values. Each culture of <see cref="OperatorProfile.Localized"/>
/// becomes a complete profile: its own texts, then those of its parent culture, then the base.
/// </summary>
internal sealed class OperatorProfileSettings
{
    private readonly List<string> _failures = [];

    private OperatorProfileSettings()
    {
    }

    /// <summary>Reads the section into the profile.</summary>
    /// <param name="section">The configuration section.</param>
    /// <param name="profile">The profile to fill.</param>
    /// <exception cref="OptionsValidationException">A value cannot be read as its type.</exception>
    public static void Read(IConfigurationSection section, OperatorProfile profile)
    {
        var reader = new OperatorProfileSettings();
        reader.Fill(new LayeredSettings([section]), profile);
        reader.FillLocalized(section, profile);
        if (reader._failures.Count > 0)
        {
            throw new OptionsValidationException(Options.DefaultName, typeof(OperatorProfile), reader._failures.Distinct(StringComparer.Ordinal));
        }
    }

    private void FillLocalized(IConfigurationSection section, OperatorProfile profile)
    {
        var overrides = section.GetSection(nameof(OperatorProfile.Localized));
        foreach (var layer in overrides.GetChildren())
        {
            if (LocalizedOverrides.Culture(layer) is not { Name.Length: > 0 } culture)
            {
                _failures.Add($"{layer.Path} must be named after a culture such as 'pt-BR' or 'pt'.");
                continue;
            }

            _failures.AddRange(LocalizedOverrides.Failures(layer, section));
            var layers = new List<IConfigurationSection>();
            for (var current = culture; current.Name.Length > 0; current = current.Parent)
            {
                layers.Add(overrides.GetSection(current.Name));
            }

            var localized = new OperatorProfile();
            Fill(new LayeredSettings([.. layers, section]), localized);
            profile.Localized[culture.Name] = localized;
        }
    }

    private void Fill(LayeredSettings settings, OperatorProfile profile)
    {
        profile.LegalName = settings[nameof(OperatorProfile.LegalName)].Text;
        profile.PostalAddress = settings[nameof(OperatorProfile.PostalAddress)].Text;
        profile.Email = settings[nameof(OperatorProfile.Email)].Text;
        profile.ServerLogRetention = Period(settings[nameof(OperatorProfile.ServerLogRetention)]);
        profile.DataProtectionOfficer = Optional(settings[nameof(OperatorProfile.DataProtectionOfficer)], Officer);
        profile.Representative = Optional(settings[nameof(OperatorProfile.Representative)], Representative);
        AddEach(settings[nameof(OperatorProfile.Identification)], profile.Identification, Line);
        AddEach(settings[nameof(OperatorProfile.SupervisoryAuthorities)], profile.SupervisoryAuthorities, Authority);
        AddEach(settings[nameof(OperatorProfile.LegalBases)], profile.LegalBases, Basis);
        AddEach(settings[nameof(OperatorProfile.Retention)], profile.Retention, Statement);
        AddEach(settings[nameof(OperatorProfile.Transfers)], profile.Transfers, Transfer);
        foreach (var region in settings[nameof(OperatorProfile.Regions)].Children)
        {
            if (region.Text is { } name)
            {
                profile.Regions.Add(name);
            }
        }

        foreach (var regime in settings[nameof(OperatorProfile.Regimes)].Children)
        {
            if (Choice<PrivacyRegime>(regime) is { } value && !profile.Regimes.Contains(value))
            {
                profile.Regimes.Add(value);
            }
        }
    }

    private static DataProtectionOfficer Officer(LayeredSettings settings) => new()
    {
        Name = settings[nameof(DataProtectionOfficer.Name)].Text,
        Email = settings[nameof(DataProtectionOfficer.Email)].Text,
    };

    private static OperatorRepresentative Representative(LayeredSettings settings) => new()
    {
        Name = settings[nameof(OperatorRepresentative.Name)].Text,
        PostalAddress = settings[nameof(OperatorRepresentative.PostalAddress)].Text,
        Email = settings[nameof(OperatorRepresentative.Email)].Text,
    };

    private static IdentificationLine Line(LayeredSettings settings) => new()
    {
        Label = settings[nameof(IdentificationLine.Label)].Text,
        Value = settings[nameof(IdentificationLine.Value)].Text,
    };

    private SupervisoryAuthority Authority(LayeredSettings settings) => new()
    {
        Name = settings[nameof(SupervisoryAuthority.Name)].Text,
        ComplaintAddress = Address(settings[nameof(SupervisoryAuthority.ComplaintAddress)]),
        Region = settings[nameof(SupervisoryAuthority.Region)].Text,
    };

    private RetentionStatement Statement(LayeredSettings settings) => new()
    {
        Label = settings[nameof(RetentionStatement.Label)].Text,
        Period = Period(settings[nameof(RetentionStatement.Period)]),
    };

    private DataTransfer Transfer(LayeredSettings settings) => new()
    {
        Processor = settings[nameof(DataTransfer.Processor)].Text,
        Region = settings[nameof(DataTransfer.Region)].Text,
        Safeguard = Choice<TransferSafeguard>(settings[nameof(DataTransfer.Safeguard)]),
        CopyAddress = Address(settings[nameof(DataTransfer.CopyAddress)]),
    };

    private LegalBasisStatement Basis(LayeredSettings settings) => new()
    {
        Feature = settings[nameof(LegalBasisStatement.Feature)].Text,
        Basis = Choice<LegalBasis>(settings[nameof(LegalBasisStatement.Basis)]),
        Interest = settings[nameof(LegalBasisStatement.Interest)].Text,
    };

    private static T? Optional<T>(LayeredSettings settings, Func<LayeredSettings, T> read)
        where T : class =>
        settings.Exists ? read(settings) : null;

    private static void AddEach<T>(LayeredSettings settings, IList<T> items, Func<LayeredSettings, T> read)
    {
        foreach (var child in settings.Children)
        {
            items.Add(read(child));
        }
    }

    private Uri? Address(LayeredSettings setting)
    {
        if (setting.Text is not { } text)
        {
            return null;
        }

        if (Uri.TryCreate(text, UriKind.Absolute, out var address) && address.Scheme == Uri.UriSchemeHttps)
        {
            return address;
        }

        _failures.Add($"{setting.Path} must be an absolute https address.");
        return null;
    }

    private RetentionPeriod? Period(LayeredSettings setting)
    {
        if (setting.Text is not { } text)
        {
            return null;
        }

        if (RetentionPeriod.TryParse(text, out var period))
        {
            return period;
        }

        _failures.Add($"{setting.Path} must be a time span such as '30.00:00:00' for 30 days, or a number of months or years such as 'P13M' or 'P5Y'.");
        return null;
    }

    private TChoice? Choice<TChoice>(LayeredSettings setting)
        where TChoice : struct, Enum
    {
        if (setting.Text is not { } text)
        {
            return null;
        }

        foreach (var value in Enum.GetValues<TChoice>())
        {
            if (string.Equals(value.ToString(), text, StringComparison.OrdinalIgnoreCase))
            {
                return value;
            }
        }

        _failures.Add($"{setting.Path} must be one of {string.Join(", ", Enum.GetNames<TChoice>())}.");
        return null;
    }
}
