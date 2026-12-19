using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace SharedKernel.SecretScanning;

/// <summary>Removes secrets from text that other people or programs will see, such as a log, a record or a comment.</summary>
public static partial class SecretRedaction
{
    // The other rules are made for notes, and take the value of every variable that is called password for a secret.
    private static readonly SecretScanContext Context = new() { CatalogRulesOnly = true };

    /// <summary>
    /// Replaces every secret that the catalog rules find with <c>[removed: rule]</c>. Private keys are found even when they are incomplete, have
    /// line numbers, or have written-out line breaks. The rules for notes are not used, because they take ordinary code for a password.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without the secrets that were found. A secret without a known form stays, such as a plain password.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    public static string Remove(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var clean = RemoveParts(text, PrivateKeys.Find(text).Select(static key => (key.Start, key.End, "private-key")));
        var secrets = SecretScanner.Default.Scan(clean, "text", Context).Concat(
            clean.Contains('\\', StringComparison.Ordinal) ? SecretScanner.Default.Scan(WithoutEscapes(clean), "text", Context) : []);
        return RemoveParts(clean, secrets.Select(static secret => (secret.Location.Start, secret.Location.End, secret.RuleId)).OrderBy(static secret => secret.Start));
    }

    private static string RemoveParts(string text, IEnumerable<(int Start, int End, string Rule)> parts)
    {
        var rest = new StringBuilder();
        var position = 0;
        foreach (var (start, end, rule) in parts.Where(static part => part.End > part.Start))
        {
            if (end > position)
            {
                rest.Append(text, position, Math.Max(start - position, 0)).Append(CultureInfo.InvariantCulture, $"[removed: {rule}]");
                position = end;
            }
        }

        return rest.Append(text, position, text.Length - position).ToString();
    }

    // In JSON, the n of a line break stands directly before a secret, which then looks like a part of a longer word. The length stays the same.
    private static string WithoutEscapes(string text) =>
        Escape().Replace(text, static match => match.Value[^1] == '"' ? new string(' ', match.Length - 1) + '"' : new string(' ', match.Length));

    [GeneratedRegex(@"\\+[nrt""]", RegexOptions.CultureInvariant)]
    private static partial Regex Escape();
}
