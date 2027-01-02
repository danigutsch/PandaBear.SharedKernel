namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>Tests the project-clusters block: the generated cluster diagram, and the failures for a project outside every cluster, a reference in a direction that is not allowed, and a temporary exception that no longer applies.</summary>
[Trait(Testing.TestTraitNames.CapabilityName, TestTraits.DocumentationGenerationCapability)]
[Trait(Testing.TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
public sealed class ProjectClusterTests
{
    private const string NoPlacementExceptions = "\"placementExceptions\": []";
    private const string NoReferenceExceptions = "\"referenceExceptions\": []";
    private const string UpwardReferenceException =
        """
        "referenceExceptions": [
          { "name": "core-uses-tool", "reason": "Until the parser moves into the library.", "source": "Library.Core", "target": "App.Tool" }
        ]
        """;

    [Fact]
    public void Verify_fails_on_a_reference_in_a_direction_that_is_not_allowed_and_names_both_projects()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("src/Library.Core", "tools/App.Tool");

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldFail(1, "'Library.Core' (Library) references 'App.Tool' (Apps), but Library may not depend on Apps.");
    }

    [Fact]
    public void Verify_passes_when_every_reference_follows_an_allowed_direction()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldSucceed("the only cross-cluster reference runs from Apps to Library, which Apps declares");
    }

    [Fact]
    public void Generate_writes_each_cluster_with_its_scope_and_project_count_and_the_allowed_directions()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();

        // Act
        var overview = repository.ReadOverview();

        // Assert
        overview.ShouldContain("Library[\"Library<br/>Libraries any application can use<br/>1 projects\"]", StringComparison.Ordinal);
        overview.ShouldContain("Apps[\"Apps<br/>Applications built on the libraries<br/>1 projects\"]", StringComparison.Ordinal);
        overview.ShouldContain("    Apps --> Library", StringComparison.Ordinal);
        overview.ShouldContain("| Cluster | Projects |\n| --- | --- |\n| Library | `Library.Core` |\n| Apps | `App.Tool` |\n", StringComparison.Ordinal);
        overview.ShouldNotContain("Temporary exception", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_lists_a_cluster_without_projects_as_none()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.ReplaceInConfig(
            "\"dependsOn\": [\"Library\"] }",
            "\"dependsOn\": [\"Library\"] },\n        { \"name\": \"Later\", \"scope\": \"Projects to come\", \"projects\": [], \"dependsOn\": [] }");

        // Act
        var run = repository.Run("generate");

        // Assert
        run.ExitCode.ShouldBe(0);
        repository.ReadOverview().ShouldContain("| Later | none |", StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_reports_drift_when_a_project_joins_a_cluster()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("src/Library.Text");

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldFail(1, "docs/architecture/overview.md");
    }

    [Fact]
    public void Verify_fails_on_a_project_that_belongs_to_no_cluster()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("tools/Stray.Tool");

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Project 'Stray.Tool' belongs to no cluster.");
    }

    [Fact]
    public void Verify_reports_every_problem_in_one_run()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("tools/Stray.Tool");
        repository.WriteProject("src/Library.Core", "tools/App.Tool");

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Project 'Stray.Tool' belongs to no cluster.");
        run.Error.ShouldContain("'Library.Core' (Library) references 'App.Tool' (Apps)", StringComparison.Ordinal);
    }

    [Fact]
    public void A_reference_to_a_project_outside_the_source_paths_is_not_judged()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("tests/Library.Core.Tests", "tools/App.Tool");
        repository.WriteProject("src/Library.Core", "tests/Library.Core.Tests");

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldSucceed("test projects lie outside src and tools, so neither their references nor references to them are judged");
    }

    [Fact]
    public void The_longest_matching_pattern_places_a_project()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.ReplaceInConfig("\"projects\": [\"App*\"]", "\"projects\": [\"App*\", \"Library.Hosting\"]");
        repository.WriteProject("src/Library.Hosting", "tools/App.Tool");

        // Act
        var run = repository.Run("generate");

        // Assert
        run.ShouldSucceed("the full name Library.Hosting in Apps beats the prefix Library* in Library, and Apps may reference its own projects");
        repository.ReadOverview().ShouldContain("Applications built on the libraries<br/>2 projects", StringComparison.Ordinal);
    }

    [Fact]
    public void A_reference_exception_lets_one_named_reference_pass_and_no_other()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("src/Library.Core", "tools/App.Tool");
        repository.WriteProject("src/Library.Text", "tools/App.Tool");
        repository.ReplaceInConfig(NoReferenceExceptions, UpwardReferenceException);

        // Act
        var run = repository.Run("generate");

        // Assert
        run.ShouldFail(1, "'Library.Text' (Library) references 'App.Tool' (Apps)");
        run.Error.ShouldNotContain("'Library.Core' (Library) references", StringComparison.Ordinal);
    }

    [Fact]
    public void Generate_draws_a_reference_exception_as_a_dashed_edge_and_lists_it_with_its_reason()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("src/Library.Core", "tools/App.Tool");
        repository.ReplaceInConfig(NoReferenceExceptions, UpwardReferenceException);

        // Act
        var run = repository.Run("generate");

        // Assert
        run.ShouldSucceed("the only reference in a direction that is not allowed is a declared exception");
        var overview = repository.ReadOverview();
        overview.ShouldContain("    Library -.->|temporary exception| Apps", StringComparison.Ordinal);
        overview.ShouldContain(
            "| `core-uses-tool` | `Library.Core` (Library) references `App.Tool` (Apps) | Until the parser moves into the library. |",
            StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_fails_on_a_reference_exception_whose_reference_is_gone()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.ReplaceInConfig(NoReferenceExceptions, UpwardReferenceException);

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Reference exception 'core-uses-tool' no longer applies");
    }

    [Fact]
    public void A_placement_exception_counts_a_project_in_a_cluster_whose_patterns_do_not_cover_it()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("tools/Stray.Tool", "src/Library.Core");
        repository.ReplaceInConfig(
            NoPlacementExceptions,
            """
            "placementExceptions": [
              { "name": "stray-before-split", "reason": "Until Stray.Tool is split.", "cluster": "Apps", "projects": ["Stray.Tool"] }
            ]
            """);

        // Act
        var run = repository.Run("generate");

        // Assert
        run.ShouldSucceed("the exception places Stray.Tool in Apps, which may depend on Library");
        var overview = repository.ReadOverview();
        overview.ShouldContain("Applications built on the libraries<br/>2 projects", StringComparison.Ordinal);
        overview.ShouldContain("| Apps | `App.Tool`, `Stray.Tool` |", StringComparison.Ordinal);
        overview.ShouldContain("| `stray-before-split` | `Stray.Tool` counted in Apps | Until Stray.Tool is split. |", StringComparison.Ordinal);
    }

    [Fact]
    public void Verify_fails_on_a_placement_exception_whose_project_is_gone()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.ReplaceInConfig(
            NoPlacementExceptions,
            """
            "placementExceptions": [
              { "name": "stray-before-split", "reason": "Until Stray.Tool is split.", "cluster": "Apps", "projects": ["Stray.Tool"] }
            ]
            """);

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Placement exception 'stray-before-split' no longer applies: 'Stray.Tool' is not a project under src, tools.");
    }

    [Fact]
    public void Verify_fails_when_two_projects_share_a_name()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("tools/Library.Core");

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Project name 'Library.Core' occurs more than once under src, tools.");
    }

    [Theory]
    [InlineData("\"sourcePaths\": [\"src\", \"tools\"]", "\"sourcePaths\": []", "requires sourcePaths")]
    [InlineData("\"name\": \"Apps\"", "\"name\": \"Library\"", "requires unique cluster names")]
    [InlineData("\"name\": \"Apps\"", "\"name\": \"\"", "requires a name for every cluster")]
    [InlineData("\"scope\": \"Applications built on the libraries\"", "\"scope\": \" \"", "requires a scope for cluster 'Apps'")]
    [InlineData("\"dependsOn\": [\"Library\"]", "\"dependsOn\": [\"Platform\"]", "cluster 'Apps' depends on 'Platform', which is not another declared cluster")]
    [InlineData("\"dependsOn\": [\"Library\"]", "\"dependsOn\": [\"Apps\"]", "cluster 'Apps' depends on 'Apps', which is not another declared cluster")]
    [InlineData("\"projects\": [\"App*\"]", "\"projects\": [\"*.Tool\"]", "cluster 'Apps' has the project pattern '*.Tool'")]
    [InlineData("\"projects\": [\"App*\"]", "\"projects\": [\"*\"]", "cluster 'Apps' has the project pattern '*'")]
    [InlineData("\"projects\": [\"App*\"]", "\"projects\": [\"Library*\"]", "declares the project pattern 'Library*' more than once")]
    [InlineData("\"clusters\": [", "\"clusters\": [null,", "must not hold a null cluster or exception")]
    [InlineData(
        NoPlacementExceptions,
        "\"placementExceptions\": [{ \"name\": \"stray\", \"reason\": \"Until split.\", \"cluster\": \"Platform\", \"projects\": [\"Stray.Tool\"] }]",
        "exception 'stray' names the cluster 'Platform', which is not declared")]
    [InlineData(
        NoPlacementExceptions,
        "\"placementExceptions\": [{ \"name\": \"stray\", \"reason\": \"Until split.\", \"cluster\": \"Apps\", \"projects\": [] }]",
        "requires projects for exception 'stray'")]
    [InlineData(
        NoPlacementExceptions,
        "\"placementExceptions\": [{ \"name\": \"stray\", \"cluster\": \"Apps\", \"projects\": [\"Stray.Tool\"] }]",
        "requires a reason for exception 'stray'")]
    [InlineData(
        NoReferenceExceptions,
        "\"referenceExceptions\": [{ \"name\": \"upward\", \"source\": \"Library.Core\", \"target\": \"App.Tool\" }]",
        "requires a reason for exception 'upward'")]
    [InlineData(
        NoReferenceExceptions,
        "\"referenceExceptions\": [{ \"name\": \"upward\", \"reason\": \"Until moved.\", \"source\": \"Library.Core\" }]",
        "requires source and target for exception 'upward'")]
    [InlineData(
        NoReferenceExceptions,
        "\"referenceExceptions\": [{ \"reason\": \"Until moved.\", \"source\": \"Library.Core\", \"target\": \"App.Tool\" }]",
        "requires a name for every exception")]
    [InlineData(
        NoReferenceExceptions,
        "\"referenceExceptions\": [{ \"name\": \"upward\", \"reason\": \"Until moved.\", \"source\": \"Library.Core\", \"target\": \"App.Tool\" },"
        + " { \"name\": \"upward\", \"reason\": \"Until moved.\", \"source\": \"Library.Core\", \"target\": \"App.Tool\" }]",
        "requires unique exception names")]
    public void Verify_rejects_an_invalid_cluster_declaration(string declared, string replacement, string expectedError)
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.ReplaceInConfig(declared, replacement);

        // Act
        var run = repository.Run("verify");

        // Assert
        run.ShouldFail(1, $"Generated block 'clusters' {expectedError}");
    }

    [Fact]
    public void Verify_rejects_a_block_without_clusters()
    {
        // Arrange
        using var workspace = new TemporaryDocumentationWorkspace();
        workspace.WriteArchitectureDoc("overview.md", DocumentationTestContent.GeneratedBlocksDocument("clusters"));
        workspace.WriteConfig(
            """
            {
              "docsPath": "docs/architecture",
              "generatorName": "test-generator",
              "blocks": [{ "name": "clusters", "targetPath": "overview.md", "kind": "project-clusters", "sourcePaths": ["src"] }]
            }
            """);

        // Act
        var run = DocumentationCommandLineRun.Invoke(workspace.RootPath, ["verify", "--config", GeneratedDocumentationScenario.ConfigPath]);

        // Assert
        run.ShouldFail(1, "Generated block 'clusters' requires clusters.");
    }

    [Fact]
    public void Scope_text_with_a_quote_or_a_pipe_stays_inside_its_node_and_its_table_cell()
    {
        // Arrange
        using var repository = ProjectClusterScenario.WithLibraryAndAppClusters();
        repository.WriteProject("src/Library.Core", "tools/App.Tool");
        repository.ReplaceInConfig("Libraries any application can use", "Libraries \\\"any\\\" application can use");
        repository.ReplaceInConfig(NoReferenceExceptions, UpwardReferenceException.Replace("Until the parser", "Parser | printer: until the parser", StringComparison.Ordinal));

        // Act
        var run = repository.Run("generate");

        // Assert
        run.ShouldSucceed("escaping must not change what the block accepts");
        var overview = repository.ReadOverview();
        overview.ShouldContain("Libraries #quot;any#quot; application can use", StringComparison.Ordinal);
        overview.ShouldContain("Parser \\| printer: until the parser", StringComparison.Ordinal);
    }
}
