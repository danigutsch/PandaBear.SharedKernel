namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>A repository whose <c>docs/architecture/overview.md</c> holds a stale generated block, with the generator configuration already written; it owns the temporary workspace and removes it on disposal.</summary>
internal sealed class GeneratedDocumentationScenario : IDisposable
{
    /// <summary>The generator configuration path relative to the repository root.</summary>
    public const string ConfigPath = "docs/architecture/generated-diagrams.json";

    private GeneratedDocumentationScenario(string staleDocument)
    {
        StaleDocument = staleDocument;
    }

    /// <summary>Gets the workspace for tests that need to change files beyond the starting state.</summary>
    public TemporaryDocumentationWorkspace Workspace { get; } = new();

    /// <summary>Gets the repository root.</summary>
    public string RootPath => Workspace.RootPath;

    /// <summary>Gets the overview document as the scenario first wrote it.</summary>
    public string StaleDocument { get; }

    /// <summary>Creates a repository whose overview holds the stale block <c>old[Old]</c> and whose configuration generates one flowchart line.</summary>
    /// <param name="generatedLine">The flowchart line the configuration generates.</param>
    /// <param name="targetPath">The configured target file under the docs path.</param>
    /// <returns>The scenario.</returns>
    public static GeneratedDocumentationScenario WithStaleOverview(string generatedLine = "newNode[New node]", string targetPath = "overview.md")
    {
        var scenario = new GeneratedDocumentationScenario(DocumentationTestContent.GeneratedBlockDocument("old[Old]"));
        scenario.Workspace.WriteArchitectureDoc("overview.md", scenario.StaleDocument);
        scenario.Workspace.WriteConfig(DocumentationTestContent.GeneratorConfig(generatedLine, targetPath));
        return scenario;
    }

    /// <summary>Creates a repository whose overview already holds the generated block, so generation changes nothing.</summary>
    /// <returns>The scenario.</returns>
    public static GeneratedDocumentationScenario WithCurrentOverview()
    {
        var scenario = WithStaleOverview();
        scenario.Generate(checkOnly: false);
        return scenario;
    }

    /// <summary>Runs the documentation generator against the repository.</summary>
    /// <param name="checkOnly">Whether to report changes without writing them.</param>
    /// <returns>The generator result.</returns>
    public DocumentationGenerationResult Generate(bool checkOnly) =>
        DocumentationGenerator.Run(RootPath, ConfigPath, checkOnly);

    /// <summary>Reads the overview document.</summary>
    /// <returns>The current document text.</returns>
    public string ReadOverview() => Workspace.ReadArchitectureDoc("overview.md");

    /// <inheritdoc />
    public void Dispose() => Workspace.Dispose();
}
