namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>A repository whose overview holds a stale generated block, whose configuration asks for the mediator topology, and whose compiler-generated call graph is supplied by the test; it owns the temporary workspace.</summary>
internal sealed class MediatorDocumentationScenario : IDisposable
{
    /// <summary>The generated call graph path relative to the repository root.</summary>
    public const string TopologyPath = "obj/generated/SharedKernel.Mediator.Generated.CallGraph.g.cs";

    private const string GraphTemplate = """"
        namespace SharedKernel.Mediator.Generated;
        internal static class MediatorCallGraph
        {
            public static string Json { get; } = """$GRAPH""";
        }
        """";
    private const string Config = $$"""
        {
          "docsPath": "docs/architecture",
          "generatorName": "test-generator",
          "blocks": [{
            "name": "sample",
            "kind": "mediator-topology",
            "sourcePath": "{{TopologyPath}}",
            "targetPath": "overview.md"
          }]
        }
        """;

    private const string DemoGraph = """"
        namespace SharedKernel.Mediator.Generated;
        internal static class MediatorCallGraph
        {
            public static string Json { get; } =
                """
                {
                  "schemaVersion": 1,
                  "requests": [
                    {
                      "request": "global::Demo.Create",
                      "kind": "command",
                      "response": "Unit",
                      "handler": "global::Demo.CreateHandler",
                      "pipelines": ["global::Demo.Validation", "global::Demo.Transaction"]
                    }
                  ],
                  "notifications": [
                    {
                      "notification": "global::Demo.Created",
                      "handlers": ["global::Demo.Audit", "global::Demo.Projection<global::Demo.Created>"],
                      "dispatch": "parallel"
                    }
                  ],
                  "streamRequests": [
                    {
                      "request": "global::Demo.Read",
                      "response": "string",
                      "handler": "<none>",
                      "pipelines": []
                    }
                  ]
                }
                """;
        }
        """";

    private MediatorDocumentationScenario()
    {
        Workspace.WriteArchitectureDoc("overview.md", DocumentationTestContent.GeneratedBlockDocument("old[Old]"));
        Workspace.WriteConfig(Config);
    }

    /// <summary>Gets the workspace.</summary>
    public TemporaryDocumentationWorkspace Workspace { get; } = new();

    /// <summary>Creates a repository whose call graph holds one command, one notification and one stream request.</summary>
    /// <returns>The scenario.</returns>
    public static MediatorDocumentationScenario WithDemoGraph() => WithGraphSource(DemoGraph);

    /// <summary>Creates a repository whose generated call graph literal holds the given JSON.</summary>
    /// <param name="json">The JSON text placed in the generated source.</param>
    /// <returns>The scenario.</returns>
    public static MediatorDocumentationScenario WithGraphJson(string json) =>
        WithGraphSource(GraphTemplate.Replace("$GRAPH", json, StringComparison.Ordinal));

    /// <summary>Creates a repository whose generated call graph source file has the given content.</summary>
    /// <param name="source">The C# source text.</param>
    /// <returns>The scenario.</returns>
    public static MediatorDocumentationScenario WithGraphSource(string source)
    {
        var scenario = new MediatorDocumentationScenario();
        scenario.Workspace.WriteFile(TopologyPath, source);
        return scenario;
    }

    /// <summary>Runs the documentation generator against the repository.</summary>
    /// <param name="checkOnly">Whether to report changes without writing them.</param>
    /// <returns>The generator result.</returns>
    public DocumentationGenerationResult Generate(bool checkOnly) =>
        DocumentationGenerator.Run(Workspace.RootPath, GeneratedDocumentationScenario.ConfigPath, checkOnly);

    /// <summary>Reads the overview document.</summary>
    /// <returns>The current document text.</returns>
    public string ReadOverview() => Workspace.ReadArchitectureDoc("overview.md");

    /// <inheritdoc />
    public void Dispose() => Workspace.Dispose();
}
