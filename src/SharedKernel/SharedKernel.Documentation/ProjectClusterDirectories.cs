using System.Text.Json;
using SharedKernel.IO;

namespace SharedKernel.Documentation;

/// <summary>The directories of the projects that one declared cluster owns, as <c>/</c>-separated paths from the repository root that end in <c>/</c>.</summary>
/// <param name="Directories">The directories of its projects and of their test projects, in ordinal order.</param>
/// <param name="UnplacedTests">The directories under <c>tests</c> whose name starts with the name of no project, so that they follow no cluster.</param>
public sealed record ProjectClusterDirectories(IReadOnlyList<string> Directories, IReadOnlyList<string> UnplacedTests)
{
    private const string TestsDirectory = "tests";

    /// <summary>
    /// Reads the cluster from the <c>project-clusters</c> block of the documentation generator configuration, so that it
    /// owns here what the generated diagram shows. A test project follows the project with the longest name that its own
    /// name starts with.
    /// </summary>
    /// <param name="rootPath">The repository root.</param>
    /// <param name="configPath">The generator configuration, relative to the root.</param>
    /// <param name="cluster">The name of the cluster.</param>
    /// <exception cref="ArgumentException">An argument is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="InvalidOperationException">The configuration is invalid, holds no such cluster, or places a project in no cluster.</exception>
    public static ProjectClusterDirectories Read(string rootPath, string configPath, string cluster)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(configPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(cluster);

        var root = Path.GetFullPath(rootPath);
        var config = JsonSerializer.Deserialize(
            BoundedReader.ReadAllText(Path.GetFullPath(configPath, root), BoundedReader.TextFileLimit), DocumentationGeneratorJsonContext.Default.DocumentationGeneratorConfig);
        var block = config?.Blocks?.Find(static block => block is { Clusters.Count: > 0 })
            ?? throw new InvalidOperationException($"{configPath} declares no project clusters.");
        if (!block.Clusters.Exists(candidate => candidate?.Name == cluster))
        {
            throw new InvalidOperationException($"{configPath} declares no cluster '{cluster}'.");
        }

        var owners = ProjectClusterDiagram.Place(root, block);
        var projects = block.SourcePaths
            .SelectMany(source => ProjectReferenceMermaidDiagram.Projects(root, source))
            .Where(project => owners[project.Name] == cluster)
            .Select(static project => Folder(project.PathParts));

        List<string> tests = [];
        List<string> unplaced = [];
        foreach (var test in Directory.Exists(Path.Combine(root, TestsDirectory)) ? ProjectReferenceMermaidDiagram.Projects(root, TestsDirectory) : [])
        {
            var subject = owners.Keys.Where(name => test.Name.StartsWith(name + ".", StringComparison.Ordinal) || test.Name == name).MaxBy(static name => name.Length);
            if (subject is null)
            {
                unplaced.Add(Folder(test.PathParts));
            }
            else if (owners[subject] == cluster)
            {
                tests.Add(Folder(test.PathParts));
            }
        }

        string[] kept = [.. projects.Concat(tests).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
        var others = block.SourcePaths.Append(TestsDirectory)
            .Where(source => Directory.Exists(Path.Combine(root, source)))
            .SelectMany(source => ProjectReferenceMermaidDiagram.Projects(root, source))
            .Select(static project => Folder(project.PathParts))
            .Except(kept, StringComparer.Ordinal);
        if (others.FirstOrDefault(other => kept.Any(directory => other.StartsWith(directory, StringComparison.Ordinal))) is { } inside)
        {
            throw new InvalidOperationException($"{inside} does not belong to cluster '{cluster}' but is inside a directory that does. Move it out first.");
        }

        return new ProjectClusterDirectories(
            kept,
            [.. unplaced.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]);
    }

    private static string Folder(string[] pathParts) => string.Join('/', pathParts[..^1]) + "/";
}
