using System.Xml.Linq;

namespace SharedKernel.Documentation;

/// <summary>
/// Builds Mermaid diagrams from SDK-style project references.
/// </summary>
internal static class ProjectReferenceMermaidDiagram
{
    /// <summary>
    /// Builds a project dependency diagram for projects accepted by <paramref name="includeProject" />.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="rootPath"/> or <paramref name="sourceRelativePath"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="includeProject"/> is <see langword="null"/>.</exception>
    public static string Build(string rootPath, string sourceRelativePath, Func<string[], bool> includeProject)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceRelativePath);
        ArgumentNullException.ThrowIfNull(includeProject);

        var edges = ProjectReferenceEdges(rootPath, sourceRelativePath, includeProject);
        return MermaidDiagram.Build(MermaidDiagram.TopBottom, MermaidDiagram.FormatEdges(edges));
    }

    /// <summary>
    /// Reads every project file below a directory with the names of the projects it references.
    /// </summary>
    /// <returns>Each project's path segments relative to <paramref name="rootPath"/>, its name, and the names of its referenced projects.</returns>
    public static IEnumerable<(string[] PathParts, string Name, IReadOnlyList<string> References)> Projects(string rootPath, string sourceRelativePath)
    {
        foreach (var project in new DirectoryInfo(Path.Combine(rootPath, sourceRelativePath)).EnumerateFiles("*.csproj", SearchOption.AllDirectories))
        {
            var relativePath = Path.GetRelativePath(rootPath, project.FullName).Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            var references = XDocument.Load(project.FullName).Root?.Descendants("ProjectReference")
                .Select(reference => reference.Attribute("Include")?.Value)
                .Where(include => !string.IsNullOrWhiteSpace(include))
                .Select(include => Path.GetFileNameWithoutExtension(include!.Replace('\\', Path.DirectorySeparatorChar)))
                .ToList() ?? [];
            yield return (relativePath.Split(Path.DirectorySeparatorChar), Path.GetFileNameWithoutExtension(project.Name), references);
        }
    }

    private static List<(string Source, string Target)> ProjectReferenceEdges(string rootPath, string sourceRelativePath, Func<string[], bool> includeProject) =>
        Projects(rootPath, sourceRelativePath)
            .Where(project => includeProject(project.PathParts))
            .SelectMany(project => project.References.Select(reference => (Source: project.Name, Target: reference)))
            .Distinct()
            .OrderBy(edge => edge.Source, StringComparer.Ordinal)
            .ThenBy(edge => edge.Target, StringComparer.Ordinal)
            .ToList();
}
