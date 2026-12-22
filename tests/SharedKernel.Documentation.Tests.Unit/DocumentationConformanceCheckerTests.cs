namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Tests that the documentation conformance checker rejects configurations and documents whose governed content, fact lists or source facts are missing, unbalanced or inconsistent.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DocumentationGenerationCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class DocumentationConformanceCheckerTests
{
    [Fact]
    public void Check_rejects_a_removed_documentation_index_table_while_fact_identifiers_remain()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithExpectedFacts(
            "<!-- doc-content:documentation-index-table:start -->\n<!-- doc-content:documentation-index-table:end -->\n\n<!-- doc-fact:documentation-index:start -->\n- current-requirement: `deprecated-docs-reviewed`\n- current-requirement: `guidance-centralized`\n<!-- doc-fact:documentation-index:end -->");
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention("documentation-index-table", "docs/README.md", "meaningful");
    }

    [Theory]
    [InlineData("required-sections-checklist")]
    [InlineData("provenance-expectations")]
    [InlineData("small-doc-exemption")]
    public void Check_rejects_removed_governance_content_while_fact_identifiers_remain(string removedBlock)
    {
        // Arrange
        using var scenario = ConformanceScenario.WithConfiguration(DocumentationTestContent.GovernanceFactConformanceConfig());
        scenario.Workspace.WriteFile(
            "docs/DOCUMENTATION_GOVERNANCE.md",
            DocumentationTestContent.GovernanceDocumentWithoutContent(removedBlock));
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention(removedBlock, "docs/DOCUMENTATION_GOVERNANCE.md", "meaningful");
    }

    [Theory]
    [InlineData("<!-- doc-content:documentation-index-table:start -->\n| Topic | Source |")]
    [InlineData("<!-- doc-content:documentation-index-table:end -->\n| Topic | Source |\n<!-- doc-content:documentation-index-table:start -->")]
    [InlineData("<!-- doc-content:documentation-index-table:start -->\n| Topic | Source |\n<!-- doc-content:documentation-index-table:start -->\n<!-- doc-content:documentation-index-table:end -->")]
    [InlineData("<!-- doc-content:documentation-index-table:start -->\n<!-- retained marker only -->\n<!-- doc-content:documentation-index-table:end -->")]
    public void Check_rejects_unbalanced_or_marker_only_governed_content(string contentBlock)
    {
        // Arrange
        using var scenario = ConformanceScenario.WithExpectedFacts(
            $"{contentBlock}\n\n<!-- doc-fact:documentation-index:start -->\n- current-requirement: `deprecated-docs-reviewed`\n- current-requirement: `guidance-centralized`\n<!-- doc-fact:documentation-index:end -->");
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention("documentation-index-table", "docs/README.md");
    }

    [Fact]
    public void Check_rejects_null_content_block_marker_collections()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithConfiguration(
            """
            {
              "checks": [
                {
                  "name": "documentation-index",
                  "documentPath": "docs/README.md",
                  "markerName": "documentation-index",
                  "factName": "current-requirement",
                  "expectedIdentifiers": ["guidance-centralized"],
                  "contentBlockMarkers": null
                }
              ]
            }
            """);
        scenario.Workspace.WriteFile(
            "docs/README.md",
            "<!-- doc-fact:documentation-index:start -->\n- current-requirement: `guidance-centralized`\n<!-- doc-fact:documentation-index:end -->");
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention("documentation-conformance.json", "null fact check collections");
    }

    [Fact]
    public void Check_rejects_empty_check_collections()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithConfiguration("{ \"checks\": [] }");
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention("documentation-conformance.json", "checks");
    }

    [Fact]
    public void Check_rejects_switch_sources_without_dispatch_facts()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithSwitchFacts(
            flows: "<!-- doc-fact:sample-events:start -->\n- current-event: `FirstEvent`\n<!-- doc-fact:sample-events:end -->",
            aggregateSource: "internal sealed class SampleAggregate { private static int Apply(object value) => value is null ? 0 : 1; }",
            projectionSource: "internal sealed class SampleProjection { private static int Apply(object value) => value is null ? 0 : 1; }");
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention("src/SampleAggregate.cs", "no switch facts");
    }

    [Fact]
    public void Check_rejects_registration_sources_without_matching_facts()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithRegistrationFacts(
            flows: "<!-- doc-fact:sample-runtime:start -->\n- current-runtime: `AddIntegrationEventOutbox`\n<!-- doc-fact:sample-runtime:end -->",
            runtimeSource: """
            internal static class SampleRuntime
            {
                public static object Entry(object builder) => builder.Configure(addRuntime: null);

                private static void Configure(object services) =>
                    services.AddHostedService<DocumentAuditRetentionHostedService>();
            }
            """);
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention("docs/architecture/FLOWS.md", "no registration facts");
    }

    [Fact]
    public void Check_rejects_top_level_argument_requirements()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithConfiguration(
            """
            {
              "checks": [
                {
                  "name": "top-level",
                  "documentPath": "docs/FLOWS.md",
                  "markerName": "top-level",
                  "factName": "current-fact",
                  "expectedIdentifiers": ["stable"],
                  "invocationRequirements": [
                    {
                      "sourcePath": "src/Program.cs",
                      "invokedMethodName": "Configure",
                      "expectedCount": 1,
                      "expectedArguments": ["addRuntime: null"]
                    }
                  ]
                }
              ]
            }
            """);
        scenario.Workspace.WriteFile(
            "docs/FLOWS.md",
            "<!-- doc-fact:top-level:start -->\n- current-fact: `stable`\n<!-- doc-fact:top-level:end -->");
        scenario.Workspace.WriteFile("src/Program.cs", "builder.Configure(addRuntime: null);");
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention("src/Program.cs", "top-level invocation arguments");
    }

    [Fact]
    public void Check_rejects_unexpected_invocation_arguments()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithRegistrationFacts(
            runtimeSource: DocumentationTestContent.SampleRuntimeSource().Replace("addRuntime: null", "addRuntime: false", StringComparison.Ordinal));
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention("src/SampleRuntime.cs", "unexpected arguments");
    }

    [Fact]
    public void Check_rejects_registration_checks_without_identifier_filters()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithConfiguration(
            """
            {
              "checks": [
                {
                  "name": "runtime",
                  "documentPath": "docs/FLOWS.md",
                  "markerName": "runtime",
                  "factName": "current-runtime",
                  "registrationSources": [
                    {
                      "sourcePath": "src/Runtime.cs",
                      "methodName": "Configure",
                      "parameterCount": 1
                    }
                  ]
                }
              ]
            }
            """);
        Action act = () => scenario.Check();

        // Act
        var exception = act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.ShouldMention("runtime", "identifier filters");
    }
}
