using System.Text;
using System.Text.RegularExpressions;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Matches the part of Stryker.NET glob syntax that mutation shards use: <c>**/</c>, <c>*</c>, <c>?</c>, and <c>[a-z]</c> classes.</summary>
internal static class StrykerGlob
{
    /// <summary>Returns whether the project-relative path, written with '/' separators, matches the pattern.</summary>
    /// <exception cref="NotSupportedException">The pattern negates with '!' or uses syntax this helper does not model.</exception>
    public static bool IsMatch(string pattern, string path)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(path);
        if ((pattern.Length > 0 && pattern[0] == '!') || pattern.Contains('{', StringComparison.Ordinal))
        {
            throw new NotSupportedException("Pattern " + pattern + " uses syntax that the shard coverage check does not model.");
        }

        var expression = new StringBuilder("\\A");
        var inClass = false;
        for (var index = 0; index < pattern.Length; index++)
        {
            var current = pattern[index];
            if (inClass)
            {
                // WHY: A class holds letters, digits, and ranges such as a-t; the pattern's own text is its regex.
                expression.Append(current);
                inClass = current != ']';
            }
            else if (current == '[')
            {
                expression.Append(current);
                inClass = true;
            }
            else if (string.CompareOrdinal(pattern, index, "**/", 0, 3) == 0)
            {
                expression.Append("(?:.*/)?");
                index += 2;
            }
            else
            {
                expression.Append(current switch
                {
                    '*' => "[^/]*",
                    '?' => "[^/]",
                    _ => Regex.Escape(current.ToString()),
                });
            }
        }

        expression.Append("\\z");
        return Regex.IsMatch(path, expression.ToString(), RegexOptions.CultureInvariant);
    }
}
