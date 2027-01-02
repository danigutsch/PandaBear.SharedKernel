namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>
/// A repository with the clusters Library (projects <c>Library*</c>) and Apps (projects <c>App*</c>, may depend on Library), the projects
/// <c>src/Library.Core</c> and <c>tools/App.Tool</c>, where the tool references the library, and a current generated cluster block in
/// <c>docs/architecture/overview.md</c>; it owns the temporary workspace and removes it on disposal.
/// </summary>
internal sealed class ProjectClusterScenario : IDisposable
{
    private const string StartingConfig =
        """
        {
          "docsPath": "docs/architecture",
          "generatorName": "test-generator",
          "blocks": [
            {
              "name": "clusters",
              "targetPath": "overview.md",
              "kind": "project-clusters",
              "sourcePaths": ["src", "tools"],
              "clusters": [
                { "name": "Library", "scope": "Libraries any application can use", "projects": ["Library*"], "dependsOn": [] },
                { "name": "Apps", "scope": "Applications built on the libraries", "projects": ["App*"], "dependsOn": ["Library"] }
              ],
              "placementExceptions": [],
              "referenceExceptions": []
            }
          ]
        }
        """;

    private readonly TemporaryDocumentationWorkspace _workspace = new();
    private string _config = StartingConfig;

    private ProjectClusterScenario()
    {
    }

    /// <summary>Creates the repository described on the type.</summary>
    /// <returns>The scenario.</returns>
    public static ProjectClusterScenario WithLibraryAndAppClusters()
    {
        var scenario = new ProjectClusterScenario();
        scenario._workspace.WriteArchitectureDoc("overview.md", DocumentationTestContent.GeneratedBlocksDocument("clusters"));
        scenario._workspace.WriteConfig(StartingConfig);
        scenario.WriteProject("src/Library.Core");
        scenario.WriteProject("tools/App.Tool", "src/Library.Core");
        scenario.Run("generate");
        return scenario;
    }

    /// <summary>Writes a project file, replacing an existing one, with one project reference per referenced directory.</summary>
    /// <param name="projectDirectory">The project directory below the root, two segments deep; its last segment names the project.</param>
    /// <param name="referencedDirectories">The directories, in the same form, of the projects it references.</param>
    public void WriteProject(string projectDirectory, params string[] referencedDirectories)
    {
        var references = referencedDirectories.Select(directory => $"""        <ProjectReference Include="..\..\{directory}\{Path.GetFileName(directory)}.csproj" />""");
        _workspace.WriteFile(
            $"{projectDirectory}/{Path.GetFileName(projectDirectory)}.csproj",
            string.Join('\n', ["<Project Sdk=\"Microsoft.NET.Sdk\">", "    <ItemGroup>", .. references, "    </ItemGroup>", "</Project>"]));
    }

    /// <summary>Replaces one fragment of the generator configuration and writes the configuration back.</summary>
    /// <param name="oldValue">The fragment the configuration holds now.</param>
    /// <param name="newValue">The fragment to write in its place.</param>
    /// <exception cref="InvalidOperationException">The configuration does not hold <paramref name="oldValue"/>.</exception>
    public void ReplaceInConfig(string oldValue, string newValue)
    {
        if (!_config.Contains(oldValue, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"The configuration does not contain '{oldValue}'.");
        }

        _config = _config.Replace(oldValue, newValue, StringComparison.Ordinal);
        _workspace.WriteConfig(_config);
    }

    /// <summary>Runs one command of the documentation tool with the scenario's configuration.</summary>
    /// <param name="command">The command name: <c>generate</c> or <c>verify</c>.</param>
    /// <returns>The recorded run.</returns>
    public CommandRun Run(string command) =>
        DocumentationCommandLineRun.Invoke(_workspace.RootPath, [command, "--config", GeneratedDocumentationScenario.ConfigPath]);

    /// <summary>Reads the directories of one cluster.</summary>
    public ProjectClusterDirectories ReadDirectories(string cluster) =>
        ProjectClusterDirectories.Read(_workspace.RootPath, GeneratedDocumentationScenario.ConfigPath, cluster);

    /// <summary>Reads the document that holds the generated cluster block.</summary>
    /// <returns>The current document text.</returns>
    public string ReadOverview() => _workspace.ReadArchitectureDoc("overview.md");

    /// <inheritdoc />
    public void Dispose() => _workspace.Dispose();
}
