namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>A repository with a documentation conformance configuration, the documents it governs and the sources it reads; it owns the temporary workspace and removes it on disposal.</summary>
internal sealed class ConformanceScenario : IDisposable
{
    /// <summary>The conformance configuration path relative to the repository root.</summary>
    public const string ConfigPath = "docs/architecture/documentation-conformance.json";

    /// <summary>The event facts that match the sample aggregate and projection.</summary>
    public const string MatchingEventFacts =
        "<!-- doc-fact:sample-events:start -->\n- current-event: `FirstEvent`\n- current-event: `SecondEvent`\n<!-- doc-fact:sample-events:end -->";

    /// <summary>The runtime facts that match the sample runtime source.</summary>
    public const string MatchingRuntimeFacts =
        "<!-- doc-fact:sample-runtime:start -->\n- current-runtime: `AddIntegrationEventOutbox`\n- current-runtime: `CatalogProjectionHostedService`\n<!-- doc-fact:sample-runtime:end -->";

    private ConformanceScenario()
    {
    }

    /// <summary>Gets the workspace for tests that change files beyond the starting state.</summary>
    public TemporaryDocumentationWorkspace Workspace { get; } = new();

    /// <summary>Gets the repository root.</summary>
    public string RootPath => Workspace.RootPath;

    /// <summary>Creates a repository holding only the given conformance configuration.</summary>
    /// <param name="configuration">The JSON configuration text.</param>
    /// <returns>The scenario.</returns>
    public static ConformanceScenario WithConfiguration(string configuration)
    {
        var scenario = new ConformanceScenario();
        scenario.Workspace.WriteFile(ConfigPath, configuration);
        return scenario;
    }

    /// <summary>Creates a repository whose event facts are checked against a switch in the sample aggregate and the sample projection.</summary>
    /// <param name="flows">The <c>FLOWS.md</c> text.</param>
    /// <param name="aggregateSource">The aggregate source.</param>
    /// <param name="projectionSource">The projection source.</param>
    /// <returns>The scenario.</returns>
    public static ConformanceScenario WithSwitchFacts(
        string flows = MatchingEventFacts, string? aggregateSource = null, string? projectionSource = null)
    {
        var scenario = WithConfiguration(DocumentationTestContent.SwitchFactConformanceConfig());
        scenario.Workspace.WriteFile("docs/architecture/FLOWS.md", flows);
        scenario.Workspace.WriteFile("src/SampleAggregate.cs", aggregateSource ?? DocumentationTestContent.SampleAggregateSource());
        scenario.Workspace.WriteFile("src/SampleProjection.cs", projectionSource ?? DocumentationTestContent.SampleProjectionSource());
        return scenario;
    }

    /// <summary>Creates a repository whose runtime facts are checked against the registrations in the sample runtime source.</summary>
    /// <param name="flows">The <c>FLOWS.md</c> text.</param>
    /// <param name="runtimeSource">The runtime source.</param>
    /// <param name="requireMissingInvocation">Whether the configuration requires an invocation the source lacks.</param>
    /// <returns>The scenario.</returns>
    public static ConformanceScenario WithRegistrationFacts(
        string flows = MatchingRuntimeFacts, string? runtimeSource = null, bool requireMissingInvocation = false)
    {
        var scenario = WithConfiguration(DocumentationTestContent.RegistrationFactConformanceConfig(requireMissingInvocation));
        scenario.Workspace.WriteFile("docs/architecture/FLOWS.md", flows);
        scenario.Workspace.WriteFile("src/SampleRuntime.cs", runtimeSource ?? DocumentationTestContent.SampleRuntimeSource());
        return scenario;
    }

    /// <summary>Creates a repository whose documentation index README carries the given content and fact markers.</summary>
    /// <param name="readme">The <c>docs/README.md</c> text.</param>
    /// <returns>The scenario.</returns>
    public static ConformanceScenario WithExpectedFacts(string readme)
    {
        var scenario = WithConfiguration(DocumentationTestContent.ExpectedFactConformanceConfig());
        scenario.Workspace.WriteFile("docs/README.md", readme);
        return scenario;
    }

    /// <summary>Replaces a source file with a symbolic link to a file outside the repository.</summary>
    /// <param name="relativePath">The source path below the repository root.</param>
    /// <param name="targetPath">The absolute path the link points to.</param>
    public void ReplaceSourceWithSymbolicLink(string relativePath, string targetPath)
    {
        var path = Path.Combine(RootPath, relativePath);
        File.Delete(path);
        File.CreateSymbolicLink(path, targetPath);
    }

    /// <summary>Runs the conformance checker against the repository.</summary>
    /// <returns>The number of facts checked.</returns>
    public int Check() => DocumentationConformanceChecker.Check(RootPath, ConfigPath);

    /// <summary>Runs <c>check --config</c> through the command line.</summary>
    /// <returns>The recorded run.</returns>
    public CommandRun RunCheckCommand() => DocumentationCommandLineRun.Invoke(RootPath, ["check", "--config", ConfigPath]);

    /// <inheritdoc />
    public void Dispose() => Workspace.Dispose();
}
