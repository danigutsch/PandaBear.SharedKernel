namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Tests the documentation tool's command line: command tree, help and version output, option parsing, and the exit codes and messages of generate, verify and check.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.CommandLineCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class DocumentationCommandLineTests
{
    private const string GeneratorConfigPath = GeneratedDocumentationScenario.ConfigPath;

    [Fact]
    public void Root_command_exposes_generate_verify_check_and_grafana()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();

        // Act
        var commandNames = DocumentationCommandLine.Create(workspace.RootPath)
            .Subcommands
            .Select(static command => command.Name)
            .ToArray();

        // Assert
        commandNames.ShouldBe(["generate", "verify", "check", "grafana"]);
    }

    [Fact]
    public void Help_writes_the_commands_to_standard_output()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["--help"]);

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("generate", StringComparison.Ordinal);
        run.Output.ShouldContain("verify", StringComparison.Ordinal);
        run.Output.ShouldContain("check", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("generate")]
    [InlineData("verify")]
    [InlineData("check")]
    public void Command_help_shows_the_config_option(string command)
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, [command, "--help"]);

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("--config <path>", StringComparison.Ordinal);
    }

    [Fact]
    public void Version_writes_to_standard_output()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["--version"]);

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldNotBeEmpty();
    }

    [Fact]
    public void Missing_command_reports_a_parse_error()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        var rootCommand = DocumentationCommandLine.Create(workspace.RootPath);

        // Act
        var parseResult = rootCommand.Parse([]);
        var run = DocumentationCommandLineRun.Invoke(parseResult);

        // Assert
        var parseError = parseResult.Errors.ShouldHaveSingleItem();
        run.ShouldFail(1, parseError.Message);
    }

    [Fact]
    public void Unknown_command_reports_a_parse_error()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["publish"]);

        // Assert
        run.ShouldFail(1, "publish");
    }

    [Theory]
    [InlineData("generate")]
    [InlineData("verify")]
    [InlineData("check")]
    public void Commands_require_the_config_option(string command)
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        var rootCommand = DocumentationCommandLine.Create(workspace.RootPath);

        // Act
        var parseResult = rootCommand.Parse([command]);
        var run = DocumentationCommandLineRun.Invoke(parseResult);

        // Assert
        parseResult.CommandResult.Command.Name.ShouldBe(command);
        var parseError = parseResult.Errors.ShouldHaveSingleItem();
        parseError.Message.ShouldContain("--config", StringComparison.Ordinal);
        run.ShouldFail(1, parseError.Message);
    }

    [Theory]
    [InlineData("generate")]
    [InlineData("verify")]
    [InlineData("check")]
    public void Commands_require_a_config_value(string command)
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        var rootCommand = DocumentationCommandLine.Create(workspace.RootPath);

        // Act
        var parseResult = rootCommand.Parse([command, "--config"]);
        var run = DocumentationCommandLineRun.Invoke(parseResult);

        // Assert
        parseResult.CommandResult.Command.Name.ShouldBe(command);
        var parseError = parseResult.Errors.ShouldHaveSingleItem();
        parseError.Message.ShouldContain("--config", StringComparison.Ordinal);
        run.ShouldFail(1, parseError.Message);
    }

    [Theory]
    [InlineData("--config", 0)]
    [InlineData("--confg", 1)]
    public void Diagram_directive_reports_whether_generate_parses_without_writing_files(string option, int expectedExitCode)
    {
        // Arrange
        using var scenario = GeneratedDocumentationScenario.WithStaleOverview();

        // Act
        var run = DocumentationCommandLineRun.Invoke(scenario.RootPath, ["[diagram]", "generate", option, GeneratorConfigPath]);

        // Assert
        run.ExitCode.ShouldBe(expectedExitCode, "Consumer caller tests read the parse result from the exit code.");
        run.Output.ShouldContain("[ generate", StringComparison.Ordinal);
        scenario.ReadOverview().ShouldBe(scenario.StaleDocument, "The directive runs instead of the command, so generate writes nothing.");
    }

    [Fact]
    public void Generate_rejects_unrecognized_options_without_writing_files()
    {
        // Arrange
        using var scenario = GeneratedDocumentationScenario.WithStaleOverview();
        var rootCommand = DocumentationCommandLine.Create(scenario.RootPath);

        // Act
        var parseResult = rootCommand.Parse(["generate", "--config", GeneratorConfigPath, "--check"]);
        var run = DocumentationCommandLineRun.Invoke(parseResult);

        // Assert
        parseResult.CommandResult.Command.Name.ShouldBe("generate");
        var parseError = parseResult.Errors.ShouldHaveSingleItem();
        parseError.Message.ShouldContain("--check", StringComparison.Ordinal);
        run.ShouldFail(1, parseError.Message);
        scenario.ReadOverview().ShouldBe(scenario.StaleDocument);
    }

    [Fact]
    public void Check_rejects_unrecognized_arguments_without_running_checks()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithSwitchFacts();
        var rootCommand = DocumentationCommandLine.Create(scenario.RootPath);

        // Act
        var parseResult = rootCommand.Parse(["check", "--config", ConformanceScenario.ConfigPath, "--unknown"]);
        var run = DocumentationCommandLineRun.Invoke(parseResult);

        // Assert
        parseResult.CommandResult.Command.Name.ShouldBe("check");
        var parseError = parseResult.Errors.ShouldHaveSingleItem();
        parseError.Message.ShouldContain("--unknown", StringComparison.Ordinal);
        run.ShouldFail(1, parseError.Message);
        run.Output.ShouldNotContain("Documentation conformance checks passed.", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_updates_stale_generated_documentation()
    {
        // Arrange
        using var scenario = GeneratedDocumentationScenario.WithStaleOverview();

        // Act
        var run = DocumentationCommandLineRun.Invoke(scenario.RootPath, ["generate", "--config", GeneratorConfigPath]);
        var updated = scenario.ReadOverview();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("Updated generated documentation:", StringComparison.Ordinal);
        run.Output.ShouldContain("- docs/architecture/overview.md", StringComparison.Ordinal);
        updated.ShouldContain("newNode[New node]", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_reports_current_generated_documentation()
    {
        // Arrange
        using var scenario = GeneratedDocumentationScenario.WithCurrentOverview();

        // Act
        var run = DocumentationCommandLineRun.Invoke(scenario.RootPath, ["generate", "--config", GeneratorConfigPath]);

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("Generated documentation is current.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("generate")]
    [InlineData("verify")]
    public void Generation_commands_report_a_missing_config_file(string command)
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, [command, "--config", GeneratorConfigPath]);

        // Assert
        run.ShouldFail(1, "Documentation generation failed:");
        run.Error.ShouldContain("generated-diagrams.json", StringComparison.Ordinal);
        run.Output.ShouldBe(string.Empty);
    }

    [Fact]
    public void Verify_reports_current_generated_documentation()
    {
        // Arrange
        using var scenario = GeneratedDocumentationScenario.WithCurrentOverview();

        // Act
        var run = DocumentationCommandLineRun.Invoke(scenario.RootPath, ["verify", "--config", GeneratorConfigPath]);

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("Generated documentation is current.", StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_reports_stale_generated_documentation_on_standard_error_without_writing_files()
    {
        // Arrange
        using var scenario = GeneratedDocumentationScenario.WithStaleOverview();
        var expectedError = string.Join(
            "\n",
            "Generated documentation is stale:",
            "- docs/architecture/overview.md",
            $"Run 'generate --config {GeneratorConfigPath}' to refresh generated documentation.",
            string.Empty);

        // Act
        var run = DocumentationCommandLineRun.Invoke(scenario.RootPath, ["verify", "--config", GeneratorConfigPath]);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe(expectedError);
        run.Output.ShouldBe(string.Empty);
        scenario.ReadOverview().ShouldBe(scenario.StaleDocument);
    }

    [Fact]
    public void Verify_reports_the_block_and_target_when_generated_markers_are_missing()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        workspace.WriteArchitectureDoc("overview.md", "# Overview");
        workspace.WriteConfig(DocumentationTestContent.GeneratorConfig("newNode[New node]"));

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["verify", "--config", GeneratorConfigPath]);

        // Assert
        run.ShouldFail(1, "sample");
        run.Error.ShouldContain("docs/architecture/overview.md", StringComparison.Ordinal);
    }

    [Fact]
    public void Check_accepts_matching_switch_facts_and_ignores_unrelated_is_patterns()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithSwitchFacts();

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("Documentation conformance checks passed.", StringComparison.Ordinal);
    }

    [Fact]
    public void Check_rejects_unrelated_is_patterns_documented_as_events()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithSwitchFacts(
            "<!-- doc-fact:sample-events:start -->\n- current-event: `bool`\n- current-event: `FirstEvent`\n- current-event: `SecondEvent`\n<!-- doc-fact:sample-events:end -->");

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ShouldFail(1, "Documentation conformance failed:");
        run.Error.ShouldContain("docs/architecture/FLOWS.md", StringComparison.Ordinal);
        run.Output.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("<!-- doc-fact:sample-events:start -->\n- current-event: `Missing end\n<!-- doc-fact:sample-events:end -->")]
    [InlineData("<!-- doc-fact:sample-events:start -->\n<!-- doc-fact:sample-events:end -->")]
    [InlineData("<!-- doc-fact:sample-events:start -->\n- current-event: `FirstEvent`\n- current-event: `FirstEvent`\n<!-- doc-fact:sample-events:end -->")]
    public void Check_reports_the_exact_document_path_for_malformed_or_duplicate_facts(string content)
    {
        // Arrange
        using var scenario = ConformanceScenario.WithSwitchFacts(content);

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ShouldFail(1, "docs/architecture/FLOWS.md");
    }

    [Fact]
    public void Check_filters_unrelated_hosted_services_from_runtime_facts()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithRegistrationFacts();

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ShouldSucceed();
    }

    [Fact]
    public void Check_reports_missing_required_runtime_invocations()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithRegistrationFacts(requireMissingInvocation: true);

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ShouldFail(1, "src/SampleRuntime.cs");
        run.Error.ShouldContain("Missing", StringComparison.Ordinal);
    }

    [Fact]
    public void Check_accepts_configured_machine_readable_facts()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithExpectedFacts(
            "<!-- doc-content:documentation-index-table:start -->\n| Topic | Canonical source |\n| --- | --- |\n| Guidance | `docs/GUIDANCE.md` |\n<!-- doc-content:documentation-index-table:end -->\n\n<!-- doc-fact:documentation-index:start -->\n- current-requirement: `deprecated-docs-reviewed`\n- current-requirement: `guidance-centralized`\n<!-- doc-fact:documentation-index:end -->");

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ShouldSucceed();
    }

    [Fact]
    public void Check_rejects_source_symlinks_outside_the_repository()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithSwitchFacts();
        using var outsideSource = new TemporaryTextDocument(DocumentationTestContent.SampleAggregateSource());
        scenario.ReplaceSourceWithSymbolicLink("src/SampleAggregate.cs", outsideSource.Path);

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("symbolic link", StringComparison.OrdinalIgnoreCase);
        run.Error.ShouldContain("src/SampleAggregate.cs", StringComparison.Ordinal);
    }

    [Fact]
    public void Check_reports_null_fact_configuration_collections()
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
                  "expectedIdentifiers": null
                }
              ]
            }
            """);
        scenario.Workspace.WriteFile(
            "docs/README.md",
            "<!-- doc-fact:documentation-index:start -->\n- current-requirement: `guidance-centralized`\n<!-- doc-fact:documentation-index:end -->");

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ShouldFail(1, "documentation-conformance.json");
    }

    [Fact]
    public void Check_reports_mismatched_switch_sources_with_the_document_and_source_paths()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithSwitchFacts(
            projectionSource: """
            internal sealed class SampleProjection
            {
                private static int Apply(object value) => value switch
                {
                    FirstEvent { } => 1,
                    ThirdEvent { } => 3,
                    _ => 0
                };
            }
            """);

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ShouldFail(1, "docs/architecture/FLOWS.md");
        run.Error.ShouldContain("src/SampleProjection.cs", StringComparison.Ordinal);
    }

    [Fact]
    public void Check_reports_null_check_entries()
    {
        // Arrange
        using var scenario = ConformanceScenario.WithConfiguration(
            """
            {
              "checks": [null]
            }
            """);

        // Act
        var run = scenario.RunCheckCommand();

        // Assert
        run.ShouldFail(1, "documentation-conformance.json");
    }
}
