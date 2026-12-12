using System.Globalization;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>
/// The tracked text files that <c>verify-references</c> scans for issue and pull request references.
/// </summary>
/// <param name="Include">Path patterns of the tracked files to scan.</param>
/// <param name="Exclude">Path patterns of included files that are not scanned, each with the reason.</param>
internal sealed record ReferenceConfiguration(string[] Include, IReadOnlyList<ReferenceExclusion> Exclude)
{
    private const string PatternRule = " must be a repository-relative path pattern with '/' separators and without empty, '.', or '..' segments.";

    /// <summary>
    /// Describes the first invalid value with its JSON path, or returns <see langword="null"/> when the section is valid.
    /// </summary>
    public string? FindError()
    {
        if (Include.Length == 0)
        {
            return "$.references.include must name at least one pattern.";
        }

        for (var index = 0; index < Include.Length; index++)
        {
            if (!RepositoryPath.IsValid(Include[index]))
            {
                return Element("$.references.include", index) + PatternRule;
            }
        }

        HashSet<string> paths = new(StringComparer.Ordinal);
        for (var index = 0; index < Exclude.Count; index++)
        {
            var (path, reason) = Exclude[index];
            var element = Element("$.references.exclude", index);
            if (!RepositoryPath.IsValid(path))
            {
                return element + ".path" + PatternRule;
            }

            if (!paths.Add(path))
            {
                return element + ".path repeats a pattern.";
            }

            if (string.IsNullOrWhiteSpace(reason) || reason.Any(char.IsControl))
            {
                return element + ".reason must explain the exclusion in one line.";
            }
        }

        return null;
    }

    private static string Element(string path, int index) => path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
}
