using System.Text.RegularExpressions;

namespace SharedKernel.Inventory.Tool;

/// <summary>Resolves the <c>${NAME}</c> forms of Compose against the documented example values, and splits a short volume at the colon that is not inside such a form.</summary>
internal static partial class ComposeInterpolation
{
    /// <summary>Returns the source of a short volume, ignoring colons inside <c>${...}</c> forms.</summary>
    internal static string VolumeSource(string mount)
    {
        var depth = 0;
        for (var index = 0; index < mount.Length; index++)
        {
            if (mount.AsSpan(index).StartsWith("${", StringComparison.Ordinal))
            {
                depth++;
                index++;
            }
            else if (mount[index] == '}' && depth > 0)
            {
                depth--;
            }
            else if (mount[index] == ':' && depth == 0)
            {
                return mount[..index];
            }
        }

        return mount;
    }

    /// <summary>Substitutes each variable that <paramref name="values"/> documents, with the Compose rules for <c>:-</c>, <c>-</c>, <c>:?</c>, <c>?</c>, <c>:+</c> and <c>+</c>, and leaves every other form as written.</summary>
    internal static string Substitute(string text, IReadOnlyDictionary<string, string> values)
        => Reference().Replace(text, match =>
        {
            var name = match.Groups[1].Value;
            var present = values.TryGetValue(name, out var value);
            var nonempty = present && value!.Length > 0;
            var operand = match.Groups[3].Value;
            return match.Groups[2].Value switch
            {
                "" => present ? value! : match.Value,
                ":-" => nonempty ? value! : operand,
                "-" => present ? value! : operand,
                ":?" => nonempty ? value! : match.Value,
                "?" => present ? value! : match.Value,
                ":+" => nonempty ? operand : string.Empty,
                "+" => present ? operand : string.Empty,
                _ => match.Value
            };
        });

    /// <summary>Allows an absolute path only inside the portable data root: both absolute, neither with <c>..</c>, and the path strictly below the root.</summary>
    internal static bool IsUnderDataRoot(string path, string root)
    {
        if (!root.StartsWith('/', StringComparison.Ordinal) || !path.StartsWith('/', StringComparison.Ordinal))
        {
            return false;
        }

        var below = Segments(path);
        var base1 = Segments(root);
        return !below.Contains("..") && !base1.Contains("..") && below.Length > base1.Length && below.Take(base1.Length).SequenceEqual(base1);
    }

    private static string[] Segments(string path) => path.Split('/', StringSplitOptions.RemoveEmptyEntries).Where(static segment => segment != ".").ToArray();

    [GeneratedRegex(@"\$\{([A-Za-z_][A-Za-z0-9_]*)(?:(:-|:\?|:\+|-|\?|\+)([^{}]*))?\}", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Reference();
}
