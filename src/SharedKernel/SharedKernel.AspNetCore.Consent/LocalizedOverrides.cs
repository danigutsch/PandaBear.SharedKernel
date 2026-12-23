using System.Globalization;
using Microsoft.Extensions.Configuration;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent;

/// <summary>Checks the <see cref="OperatorProfile.Localized"/> section: only texts and links differ by culture, and only where the base profile has the entry.</summary>
internal static class LocalizedOverrides
{
    private const string AnyIndex = "*";

    private static readonly HashSet<string> LocalizableKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        nameof(OperatorProfile.PostalAddress),
        Key(nameof(OperatorProfile.Representative), nameof(OperatorRepresentative.PostalAddress)),
        Key(nameof(OperatorProfile.Identification), AnyIndex, nameof(IdentificationLine.Label)),
        Key(nameof(OperatorProfile.Identification), AnyIndex, nameof(IdentificationLine.Value)),
        Key(nameof(OperatorProfile.SupervisoryAuthorities), AnyIndex, nameof(SupervisoryAuthority.Name)),
        Key(nameof(OperatorProfile.SupervisoryAuthorities), AnyIndex, nameof(SupervisoryAuthority.ComplaintAddress)),
        Key(nameof(OperatorProfile.SupervisoryAuthorities), AnyIndex, nameof(SupervisoryAuthority.Region)),
        Key(nameof(OperatorProfile.LegalBases), AnyIndex, nameof(LegalBasisStatement.Interest)),
        Key(nameof(OperatorProfile.Retention), AnyIndex, nameof(RetentionStatement.Label)),
        Key(nameof(OperatorProfile.Transfers), AnyIndex, nameof(DataTransfer.CopyAddress)),
    };

    /// <summary>Reads a culture from the key of its section.</summary>
    /// <param name="section">The section of the culture.</param>
    /// <returns>The culture, or <see langword="null"/> when the key names none.</returns>
    public static CultureInfo? Culture(IConfigurationSection section)
    {
        try
        {
            return CultureInfo.GetCultureInfo(section.Key, predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }

    /// <summary>Finds the overrides of a culture that are not allowed.</summary>
    /// <param name="culture">The section of the culture.</param>
    /// <param name="profile">The section of the base profile.</param>
    /// <returns>A message for each, which names the setting and not its value.</returns>
    public static IEnumerable<string> Failures(IConfigurationSection culture, IConfigurationSection profile)
    {
        foreach (var setting in Leaves(culture))
        {
            var key = setting.Path[(culture.Path.Length + 1)..];
            var pattern = Key([.. key.Split(ConfigurationPath.KeyDelimiter).Select(static part => part.All(char.IsAsciiDigit) ? AnyIndex : part)]);
            if (!LocalizableKeys.Contains(pattern))
            {
                yield return $"{setting.Path} must not be set: it cannot differ by culture.";
            }
            else if (ConfigurationPath.GetParentPath(key) is { } parent && !profile.GetSection(parent).Exists())
            {
                yield return $"{setting.Path} must override an entry of {profile.Path}, which has none there.";
            }
        }
    }

    private static IEnumerable<IConfigurationSection> Leaves(IConfigurationSection section) =>
        section.GetChildren().SelectMany(static child => child.GetChildren().Any() ? Leaves(child) : [child]);

    private static string Key(params string[] parts) => ConfigurationPath.Combine(parts);
}
