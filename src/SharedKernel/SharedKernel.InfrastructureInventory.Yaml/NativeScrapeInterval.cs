using System.Globalization;
using System.Text;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads the effective scrape period used to resolve dashboard rate windows.</summary>
internal static class NativeScrapeInterval
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    /// <summary>Reads the global scrape interval from a verified native configuration.</summary>
    /// <exception cref="FormatException">The interval is missing or uses an unsupported duration.</exception>
    internal static TimeSpan Read(ReadOnlyMemory<byte> bytes)
    {
        var config = YamlDocumentReader.Read(StrictUtf8.GetString(bytes.Span));
        var text = config["global"]?["scrape_interval"]?.GetValue<string>()?.Trim() ?? throw new FormatException("Missing global scrape interval.");
        var multiplier = 1000m;
        if (text.EndsWith("ms", StringComparison.Ordinal))
        {
            text = text[..^2];
            multiplier = 1;
        }
        else if (text.Length > 0 && char.IsAsciiLetter(text[^1]))
        {
            multiplier = text[^1] switch { 's' => 1000, 'm' => 60_000, 'h' => 3_600_000, _ => throw new FormatException("Invalid scrape interval unit.") };
            text = text[..^1];
        }

        var millis = decimal.Parse(text, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture) * multiplier;
        return millis > 0 && millis == decimal.Truncate(millis) ? TimeSpan.FromMilliseconds(checked((long)millis)) : throw new FormatException("Invalid scrape interval.");
    }
}
