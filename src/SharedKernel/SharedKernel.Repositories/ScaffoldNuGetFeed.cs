using System.Xml.Linq;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>Extends the standard NuGet seed with the repository owner's local source and package mappings.</summary>
internal static class ScaffoldNuGetFeed
{
    /// <summary>Renders the selected local feed, preserving the catalog's public source and audit source.</summary>
    /// <exception cref="InvalidOperationException">The feed or its mappings cannot be used with the selected features.</exception>
    internal static string Render(string standard, bool selected, RepositoryPolicySources? sources)
    {
        var feed = sources?.NuGetLocalFeed;
        var patterns = sources?.NuGetLocalPackages ?? [];
        if (feed is null && patterns.Count == 0)
        {
            return standard;
        }

        if (!selected)
        {
            throw new InvalidOperationException("The local feed policy requires the nuget-config feature.");
        }

        var location = feed?.StartsWith("./", StringComparison.Ordinal) == true ? feed[2..] : feed;
        if (!RepositoryPath.IsValid(location) || location.Any(static c => char.IsControl(c) || c is '%' or '*' or '?' or '<' or '>' or '"' or '|'))
        {
            throw new InvalidOperationException("--nuget-local-feed requires a repository-relative directory, such as .tmp/feed.");
        }

        if (patterns.Count == 0 || !patterns.All(IsPackagePattern))
        {
            throw new InvalidOperationException("Supply at least one local package pattern as an exact ID or a nonempty prefix with a trailing '*'.");
        }

        var document = XDocument.Parse(standard);
        var root = document.Root!;
        root.Element("packageSources")!.Add(new XElement("add", new XAttribute("key", "local"), new XAttribute("value", location)));
        var mapping = new XElement("packageSource", new XAttribute("key", "local"),
            patterns.Order(StringComparer.Ordinal).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(static pattern => new XElement("package", new XAttribute("pattern", pattern))));
        root.Element("packageSourceMapping")!.Add(mapping);
        return document.Declaration + "\n" + document;
    }

    private static bool IsPackagePattern(string? pattern)
    {
        if (string.IsNullOrEmpty(pattern) || pattern == "*")
        {
            return false;
        }

        if (pattern[^1] != '*')
        {
            return ScaffoldPackageId.IsValid(pattern);
        }

        var prefix = pattern[..^1];
        return ScaffoldPackageId.IsValid(prefix) || ScaffoldPackageId.IsValid(prefix + "a");
    }
}
