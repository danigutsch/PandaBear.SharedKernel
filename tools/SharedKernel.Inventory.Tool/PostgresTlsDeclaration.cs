using System.Net;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>What the PostgreSQL TLS identity of one site must say about itself: the common name, the names a client dials and how long it lasts. It holds no key material.</summary>
/// <param name="Subject">The common name of the certificate.</param>
/// <param name="Names">The DNS names and IP addresses in canonical form that the certificate covers; a client with <c>sslmode=verify-full</c> matches one of them against what it dials.</param>
/// <param name="Days">The days the certificate is valid for, counted from the moment it is minted.</param>
internal sealed record PostgresTlsDeclaration(string Subject, IReadOnlyList<string> Names, int Days)
{
    /// <summary>The validity of the certificate that the tool replaces: ten years.</summary>
    internal const int DefaultDays = 3650;

    /// <summary>Reads and validates the whole declaration before any file is read or written.</summary>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A field is missing, unknown or malformed.</exception>
    internal static async Task<PostgresTlsDeclaration> Read(string path, CancellationToken ct)
    {
        var root = await SmokeDeclaration.Root(path, ["version", "subject", "names"], ["days"], ct).ConfigureAwait(false);
        var names = Items(root["names"]).Select(static node => Name(Text(node))).ToList();
        if (names.Count is 0 or > 16 || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Count)
        {
            throw new FormatException("Declare between one and sixteen distinct names.");
        }

        var days = root.TryGetValue("days", out var value) ? Count(value, DefaultDays) : DefaultDays;
        return days == 0 ? throw new FormatException("days must be at least 1.") : new(CommonName(Text(root["subject"])), names, days);
    }

    private static string CommonName(string text)
        => text.Length <= 64 && text.All(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')
            ? text : throw new FormatException("subject is a common name of at most 64 letters, digits, '-', '_' and '.'.");

    private static string Name(string text)
    {
        if (IPAddress.TryParse(text, out var address))
        {
            var canonical = address.ToString();
            return string.Equals(canonical, text, StringComparison.OrdinalIgnoreCase) ? canonical : throw new FormatException("An address must be written in its canonical form.");
        }

        var labels = text.Split('.');
        return text.Length <= 253 && labels.All(Label) ? text : throw new FormatException("A name must be a DNS name or an IP address.");
    }

    private static bool Label(string label)
        => label.Length is > 0 and <= 63 && label.All(static c => char.IsAsciiLetterOrDigit(c) || c == '-') && label[0] != '-' && label[^1] != '-';
}
