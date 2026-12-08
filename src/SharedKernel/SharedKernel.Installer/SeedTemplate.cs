using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.Results;

namespace SharedKernel.Installer;

/// <summary>Resolves each placeholder once and checks the field set before returning any rendered content.</summary>
internal static partial class SeedTemplate
{
    [GeneratedRegex("__([A-Za-z0-9_]+?)__|__", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    /// <summary>Renders the supplied field set and optionally checks each insertion is an entire YAML block scalar value.</summary>
    internal static Result<string> Render(string template, Dictionary<string, string> fields, bool yaml)
    {
        if (string.IsNullOrWhiteSpace(template))
        {
            return Invalid("template", "Supply the installer template.");
        }

        HashSet<string> used = new(StringComparer.Ordinal);
        var text = new StringBuilder(template.Length);
        var start = 0;
        foreach (Match match in Placeholder().Matches(template))
        {
            var name = match.Groups[1].Value;
            if (!fields.TryGetValue(name, out var value) || (yaml && !IsEntireScalar(template, match)))
            {
                return Invalid("template", "The template contains an unknown, malformed or misplaced placeholder.");
            }

            used.Add(name);
            text.Append(template, start, match.Index - start).Append(value);
            start = match.Index + match.Length;
        }

        return used.Count == fields.Count
            ? Result.Ok(text.Append(template, start, template.Length - start).ToString())
            : Invalid("template", "The installer template is missing a required field.");
    }

    /// <summary>Returns a redacted field error.</summary>
    internal static Result<string> Invalid(string field, string message) => Result.Invalid<string>(message, field, message);

    private static bool IsEntireScalar(string template, Match match)
    {
        var prefix = template.AsSpan(0, match.Index);
        var line = prefix[(prefix.LastIndexOf('\n') + 1)..].Trim();
        var remaining = template.AsSpan(match.Index + match.Length);
        var newline = remaining.IndexOf('\n');
        var suffix = (newline >= 0 ? remaining[..newline] : remaining).Trim();
        return (line.SequenceEqual("-") || line.EndsWith(":", StringComparison.Ordinal)) && suffix.IsEmpty;
    }
}
