namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Exercises the generated mediator topology through the documentation generator.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DocumentationGenerationCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class MediatorDocumentationTests
{
    [Fact]
    public void Run_generates_ordered_mediator_topology_from_compiler_output()
    {
        // Arrange
        using var scenario = MediatorDocumentationScenario.WithDemoGraph();

        // Act
        scenario.Generate(checkOnly: false);
        var updated = scenario.ReadOverview();
        var verified = scenario.Generate(checkOnly: true);

        // Assert
        updated.ShouldContain("command Demo.Create", StringComparison.Ordinal);
        updated.ShouldContain("Validation", StringComparison.Ordinal);
        updated.ShouldContain("Transaction", StringComparison.Ordinal);
        updated.ShouldContain("CreateHandler", StringComparison.Ordinal);
        updated.IndexOf("Validation", StringComparison.Ordinal).ShouldBeLessThan(updated.IndexOf("Transaction", StringComparison.Ordinal));
        updated.ShouldContain("notification Demo.Created (parallel)", StringComparison.Ordinal);
        updated.ShouldContain("Audit", StringComparison.Ordinal);
        updated.ShouldContain("Demo.Projection#60;Demo.Created#62;", StringComparison.Ordinal);
        updated.ShouldContain("stream Demo.Read", StringComparison.Ordinal);
        updated.ShouldContain("No unique handler", StringComparison.Ordinal);
        verified.ChangedFiles.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"schemaVersion": "1"}""")]
    [InlineData("""{"schemaVersion": 1.5}""")]
    [InlineData("""{"schemaVersion": 9}""")]
    public void Run_reports_an_unsupported_mediator_topology_version(string json)
    {
        // Arrange
        using var scenario = MediatorDocumentationScenario.WithGraphJson(json);
        Action act = () => scenario.Generate(checkOnly: true);

        // Act
        var failure = act.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.ShouldMention("Unsupported mediator call graph schema", MediatorDocumentationScenario.TopologyPath);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("""{"schemaVersion": 1}""")]
    [InlineData("""{"schemaVersion": 1, "requests": true}""")]
    [InlineData("""{"schemaVersion": 1, "requests": [{"kind": null}]}""")]
    [InlineData("""{"schemaVersion": 1, "requests": [{"kind": "query", "request": "Find", "pipelines": [null]}]}""")]
    [InlineData("""{"schemaVersion": 1, "requests": [], "notifications": [{"notification": "Event", "dispatch": "parallel", "handlers": [null]}]}""")]
    public void Run_reports_malformed_mediator_graph_JSON(string json)
    {
        // Arrange
        using var scenario = MediatorDocumentationScenario.WithGraphJson(json);
        Action act = () => scenario.Generate(checkOnly: false);

        // Act
        var failure = act.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.ShouldMention("Invalid mediator call graph JSON", MediatorDocumentationScenario.TopologyPath);
        scenario.ReadOverview().ShouldContain("old[Old]", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("namespace SharedKernel.Mediator.Generated;")]
    [InlineData("namespace SharedKernel.Mediator.Generated; internal static class MediatorCallGraph { public static string Json { get; } = Other.Json; }")]
    public void Run_requires_a_generated_mediator_graph_literal(string source)
    {
        // Arrange
        using var scenario = MediatorDocumentationScenario.WithGraphSource(source);
        Action act = () => scenario.Generate(checkOnly: true);

        // Act
        var failure = act.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.ShouldMention("Missing the generated mediator call graph JSON", MediatorDocumentationScenario.TopologyPath);
    }

    [Fact]
    public void Run_renders_an_empty_mediator_graph()
    {
        // Arrange
        const string emptyGraph = """{"schemaVersion": 1, "requests": [], "notifications": [], "streamRequests": []}""";
        using var scenario = MediatorDocumentationScenario.WithGraphJson(emptyGraph);

        // Act
        scenario.Generate(checkOnly: false);
        var updated = scenario.ReadOverview();

        // Assert
        updated.ShouldContain("No mediator contracts", StringComparison.Ordinal);
    }
}
