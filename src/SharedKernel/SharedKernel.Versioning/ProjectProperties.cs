using System.Xml.Linq;

namespace SharedKernel.Versioning;

/// <summary>Reads what the project files of a repository declare, without evaluating them.</summary>
internal static class ProjectProperties
{
    /// <summary>Lists the project files under a directory of the repository in ordinal order, without build output; none when the directory does not exist.</summary>
    /// <param name="repoRoot">The repository root.</param>
    /// <param name="directory">The directory, relative to the root.</param>
    public static string[] FindProjects(string repoRoot, string directory)
    {
        var path = Path.Combine(repoRoot, directory);
        return Directory.Exists(path)
            ? [.. Directory.EnumerateFiles(path, "*.csproj", SearchOption.AllDirectories)
                .Where(project => !Path.GetRelativePath(path, project).Split(Path.DirectorySeparatorChar).Any(static part => part is "bin" or "obj"))
                .Order(StringComparer.Ordinal)]
            : [];
    }

    /// <summary>Reads the trimmed text of the last element of each name, or an empty string when the project has none.</summary>
    /// <param name="project">The project file.</param>
    /// <param name="names">The property names.</param>
    public static Dictionary<string, string> Read(string project, params string[] names)
    {
        var document = XDocument.Load(project);
        return names.ToDictionary(
            static name => name,
            name => document.Descendants("PropertyGroup").Elements(name).LastOrDefault()?.Value.Trim() ?? string.Empty,
            StringComparer.Ordinal);
    }
}
