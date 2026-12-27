using System.Net;
using System.Text.Json;
using SharedKernel.Forge;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Runs the repo-config tool end to end in temporary workspaces, covering init, verify, get, set and the GitHub sync, import and project integration.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
[Collection(RepoConfigToolEnvironmentGroup.Name)]
public sealed class RepoConfigToolApplicationTests
{
    [Fact]
    public async Task Verify_reports_missing_roadmap_structure()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Repository config verification failed:");
        run.Error.ShouldContain("roadmap: Missing required directory.", StringComparison.Ordinal);
        run.Error.ShouldContain("roadmap/config.json: Missing required file.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Init_creates_structure_that_verify_accepts()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();

        // Act
        var initRun = await repository.Run("init");
        var verifyRun = await repository.Run("verify");

        // Assert
        initRun.ShouldSucceed();
        verifyRun.ShouldSucceed();
        verifyRun.Output.ShouldContain("Repository config is valid.", StringComparison.Ordinal);
        repository.Workspace.FileExists("roadmap/config.json").ShouldBeTrue();
        repository.Workspace.FileExists("roadmap/items/RM-001-roadmap-gitops.json").ShouldBeTrue();
    }

    [Fact]
    public async Task Init_writes_full_schema_templates()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();

        // Act
        var run = await repository.Run("init");
        var configSchemaText = repository.Workspace.ReadFile("roadmap/schema/roadmap-config.schema.json");
        var itemSchemaText = repository.Workspace.ReadFile("roadmap/schema/roadmap-item.schema.json");

        // Assert
        run.ShouldSucceed();
        configSchemaText.ShouldContain("\"required\": [", StringComparison.Ordinal);
        configSchemaText.ShouldContain("\"$schema\": \"https://json-schema.org/draft/2020-12/schema\"", StringComparison.Ordinal);
        configSchemaText.ShouldNotContain("github.com/", StringComparison.Ordinal);
        configSchemaText.ShouldContain("\"integrations\"", StringComparison.Ordinal);
        itemSchemaText.ShouldContain("\"$schema\": \"https://json-schema.org/draft/2020-12/schema\"", StringComparison.Ordinal);
        itemSchemaText.ShouldNotContain("github.com/", StringComparison.Ordinal);
        itemSchemaText.ShouldContain("\"size\"", StringComparison.Ordinal);
        itemSchemaText.ShouldContain("\"uniqueItems\": true", StringComparison.Ordinal);
        itemSchemaText.ShouldContain("\"minimum\": 0.1", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Init_writes_portable_roadmap_readme_command()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();

        // Act
        var run = await repository.Run("init");
        var readmeText = repository.Workspace.ReadFile("roadmap/README.md");

        // Assert
        run.ShouldSucceed();
        readmeText.ShouldContain("dotnet repo verify", StringComparison.Ordinal);
        readmeText.ShouldNotContain("dotnet run --project", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_excludes_untriaged_items_from_executable_priority_queries()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.WriteFile("roadmap/items/RM-002-untriaged.json", RoadmapTestContent.UntriagedIssueJson);

        // Act
        var verifyRun = await repository.Run("verify");
        var getRun = await repository.Run("get", "next-priority");

        // Assert
        verifyRun.ShouldSucceed();
        getRun.ShouldSucceed();
        getRun.Output.ShouldContain("RM-001", StringComparison.Ordinal);
        getRun.Output.ShouldNotContain("RM-002", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_escapes_control_characters_in_item_titles()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var item = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json")
            .Replace(
                "Establish GitOps roadmap and repo configuration tooling",
                "First line\\n\\u001b[31mSecond line",
                StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", item);

        // Act
        var run = await repository.Run("get", "next-priority");
        var outputLines = run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        run.ShouldSucceedQuietly();
        outputLines.Length.ShouldBe(1);
        run.Output.ShouldNotContain("\u001b", StringComparison.Ordinal);
        run.Output.ShouldContain("\\u000A", StringComparison.Ordinal);
        run.Output.ShouldContain("\\u001B", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_does_not_emit_control_characters_from_an_invalid_item_ID_prefix()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var config = repository.Workspace.ReadFile("roadmap/config.json")
            .Replace("\"itemIdPrefix\": \"RM\"", "\"itemIdPrefix\": \"RM\\n\\u001b\"", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/config.json", config);

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldContain("itemIdPrefix may contain only ASCII letters, digits, underscores, and hyphens.", StringComparison.Ordinal);
        run.Error.ShouldNotContain("\u001b", StringComparison.Ordinal);
        run.Error.ShouldNotContain("RM\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_blocking_overview_escapes_control_characters_in_item_IDs()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        const string itemId = "RM-002\n\u001b";
        var serializedItemId = JsonSerializer.Serialize(itemId);
        var blockedItem = RoadmapTestContent.BlockedIssueJson.Replace("\"RM-002\"", serializedItemId, StringComparison.Ordinal);
        var blockerItem = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json")
            .Replace("\"blocks\": []", $"\"blocks\": [{serializedItemId}]", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", blockerItem);
        repository.Workspace.WriteFile("roadmap/items/RM-002-blocked.json", blockedItem);
        repository.Workspace.WriteFile(
            "roadmap/order.json",
            $$"""
            {
              "ordering": "lower order values are higher priority",
              "items": ["RM-001", {{serializedItemId}}]
            }
            """);

        // Act
        var run = await repository.Run("get", "blocking-overview");
        var outputLines = run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);

        // Assert
        run.ShouldSucceedQuietly();
        outputLines.Length.ShouldBe(1);
        run.Output.ShouldNotContain("\u001b", StringComparison.Ordinal);
        run.Output.ShouldContain("RM-002\\u000A\\u001B blocked by RM-001", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"order\": 20,")]
    [InlineData("\"scoring\": { \"reach\": 10, \"impact\": 3, \"confidence\": 0.8, \"effort\": 2 },")]
    public async Task Verify_rejects_priority_inputs_on_untriaged_items(string priorityInput)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var itemText = RoadmapTestContent.UntriagedIssueJson.Replace("\"theme\":", $"{priorityInput}\n  \"theme\":", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-002-untriaged.json", itemText);

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Untriaged roadmap items must not define priority inputs.");
    }

    [Fact]
    public async Task Verify_rejects_untriaged_items_in_order_JSON()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.WriteFile("roadmap/items/RM-002-untriaged.json", RoadmapTestContent.UntriagedIssueJson);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\"] }");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "order.json must not contain untriaged item: RM-002.");
    }

    [Fact]
    public async Task Get_blockers_of_renders_untriaged_items_without_priority_values()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"blockedBy\": []", "\"blockedBy\": [\"RM-002\"]");
        var untriagedItem = RoadmapTestContent.UntriagedIssueJson.Replace("\"blocks\": []", "\"blocks\": [\"RM-001\"]", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-002-untriaged.json", untriagedItem);

        // Act
        var run = await repository.Run("get", "blockers-of", "RM-001");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("RM-002 | issue | ready | untriaged", StringComparison.Ordinal);
        run.Output.ShouldNotContain("order", StringComparison.Ordinal);
        run.Output.ShouldNotContain("score", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Init_writes_templates_with_resolvable_local_schema_references()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();

        // Act
        var run = await repository.Run("init");
        using var configDocument = JsonDocument.Parse(repository.Workspace.ReadFile("roadmap/config.json"));
        using var itemDocument = JsonDocument.Parse(repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json"));
        var configSchema = configDocument.RootElement.GetProperty("$schema").GetString();
        var itemSchema = itemDocument.RootElement.GetProperty("$schema").GetString();
        var configSchemaPath = Path.GetFullPath(Path.Combine(repository.RootPath, "roadmap", configSchema ?? string.Empty));
        var itemSchemaPath = Path.GetFullPath(Path.Combine(repository.RootPath, "roadmap/items", itemSchema ?? string.Empty));

        // Assert
        run.ShouldSucceed();
        File.Exists(configSchemaPath).ShouldBeTrue();
        File.Exists(itemSchemaPath).ShouldBeTrue();
    }

    [Fact]
    public async Task Set_updates_github_repository_config()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();

        // Act
        var run = await repository.Run("set", "github.repository", "example/repository");
        var configText = repository.Workspace.ReadFile("roadmap/config.json");

        // Assert
        run.ShouldSucceed();
        configText.ShouldContain("\"repository\": \"example/repository\"", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Set_preserves_existing_github_projection_settings_and_valid_config()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();

        // Act
        var setRun = await repository.Run("set", "github.repository", "example/repository");
        var verifyRun = await repository.Run("verify");
        using var document = JsonDocument.Parse(repository.Workspace.ReadFile("roadmap/config.json"));
        var github = document.RootElement.GetProperty("integrations").GetProperty("github");

        // Assert
        setRun.ShouldSucceed();
        verifyRun.ShouldSucceed();
        github.GetProperty("enabled").GetBoolean().ShouldBeFalse();
        github.GetProperty("sourceOfTruth").GetString().ShouldBe("projection");
        github.GetProperty("repository").GetString().ShouldBe("example/repository");
    }

    [Fact]
    public async Task Verify_rejects_obsolete_github_project_field_mapping()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", "\"sourceOfTruth\": \"projection\"", "\"sourceOfTruth\": \"projection\",\n      \"projectFieldMapping\": {}");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "integrations.github.projectFieldMapping is not supported.");
    }

    [Fact]
    public async Task Verify_rejects_invalid_github_projection_source_of_truth()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", "\"sourceOfTruth\": \"projection\"", "\"sourceOfTruth\": \"manual\"");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "integrations.github.sourceOfTruth must be projection.");
    }

    [Fact]
    public async Task Verify_allows_missing_github_projection_source_of_truth()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", ",\n      \"sourceOfTruth\": \"projection\"", string.Empty);

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldSucceedQuietly();
    }

    [Theory]
    [InlineData("owner only")]
    [InlineData("owner/repo?state=closed")]
    [InlineData("owner/repo#fragment")]
    [InlineData("owner/repo\\path")]
    [InlineData("owner--name/repository")]
    public async Task Set_rejects_invalid_github_repository_config(string repository)
    {
        // Arrange
        using var scenario = await RepoConfigScenario.Initialized();

        // Act
        var run = await scenario.Run("set", "github.repository", repository);
        var configText = scenario.Workspace.ReadFile("roadmap/config.json");

        // Assert
        run.ShouldFail(1, "github.repository must be shaped as owner/repository.");
        configText.ShouldNotContain(JsonSerializer.Serialize(repository), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_reports_unknown_dependencies()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"dependencies\": []", "\"dependencies\": [\"RM-404\"]");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Unknown dependency: RM-404.");
    }

    [Fact]
    public async Task Verify_reports_duplicate_roadmap_IDs_without_aborting_diagnostics()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.WriteFile("roadmap/items/RM-001-copy.json", repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json"));

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Duplicate roadmap item id: RM-001.");
        run.Error.ShouldNotContain("repo:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_reports_invalid_parent_type()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"theme\":", "\"parent\": 7,\n  \"theme\":");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "parent must be a string when present.");
    }

    [Fact]
    public async Task Verify_rejects_blank_parent()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"theme\":", "\"parent\": \"   \",\n  \"theme\":");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "parent must not be blank when present.");
    }

    [Fact]
    public async Task Verify_rejects_item_as_its_own_parent()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"theme\":", "\"parent\": \"RM-001\",\n  \"theme\":");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Roadmap item cannot reference itself as parent.");
    }

    [Fact]
    public async Task Verify_reports_parent_cycles()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"theme\":", "\"parent\": \"RM-002\",\n  \"theme\":");
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", RoadmapTestContent.HigherPriorityIssueJson);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-002\", \"RM-001\"] }");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "parent cycle includes RM-001.");
    }

    [Fact]
    public async Task Verify_rejects_github_subissues_in_favor_of_parent_links()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var itemText = RoadmapTestContent.IssueWithGitHubMappingJson
            .Replace("\"issue\": 997", "\"issue\": 998,\n      \"subIssues\": [1000]", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", itemText);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\"] }");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "integrations.github.subIssues is not supported; use parent links.");
    }

    [Fact]
    public async Task Verify_reports_confidence_below_documented_range()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"confidence\": 0.8", "\"confidence\": 0.09");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "confidence must be between 0.1 and 1.0.");
    }

    [Fact]
    public async Task Verify_reports_missing_item_ID_prefix()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", "  \"itemIdPrefix\": \"RM\",\n", string.Empty);

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Missing required string property: itemIdPrefix.");
    }

    [Fact]
    public async Task Verify_reports_missing_integrations_object()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var configText = repository.Workspace.ReadFile("roadmap/config.json");
        var integrationsStart = configText.IndexOf("  \"integrations\": {", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/config.json", configText[..integrationsStart].TrimEnd().TrimEnd(',') + Environment.NewLine + "}" + Environment.NewLine);

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Missing required object property: integrations.");
    }

    [Fact]
    public async Task Verify_reports_duplicate_config_array_values()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", "\"done\",\n      \"dropped\"", "\"done\",\n      \"done\",\n      \"dropped\"");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "project.closedStatuses contains a duplicate value: done.");
    }

    [Fact]
    public async Task Verify_reports_invalid_config_array_values()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", "\"done\",\n      \"dropped\"", "\"done\",\n      7");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "project.closedStatuses must contain only non-empty strings.");
    }

    [Fact]
    public async Task Verify_rejects_config_array_values_with_leading_or_trailing_whitespace()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", "\"done\",\n      \"dropped\"", "\"done \",\n      \"dropped\"");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "project.closedStatuses must not contain leading or trailing whitespace.");
    }

    [Fact]
    public async Task Verify_rejects_obsolete_project_tag_fields()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", "\"project\": {", "\"project\": {\n    \"tagFields\": [],");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "project.tagFields is not supported.");
    }

    [Fact]
    public async Task Verify_rejects_item_array_values_with_leading_or_trailing_whitespace()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"area: tooling\"", "\"area: tooling \"");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "labels must not contain leading or trailing whitespace.");
    }

    [Theory]
    [InlineData("[]", "integrations must be a JSON object when present.")]
    [InlineData("{ \"github\": [] }", "integrations.github must be a JSON object when present.")]
    public async Task Verify_reports_malformed_item_integrations(string integrations, string expectedMessage)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", $"\"integrations\": {integrations},\n  \"labels\": [");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain(expectedMessage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_reports_malformed_item_integrations_when_the_item_ID_is_invalid()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var itemText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        var malformedItem = itemText
            .Replace("\"id\": \"RM-001\"", "\"id\": \"\"", StringComparison.Ordinal)
            .Replace("\"labels\": [", "\"integrations\": [],\n  \"labels\": [", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", malformedItem);

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Missing required string property: id.");
        run.Error.ShouldContain("integrations must be a JSON object when present.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("owner only")]
    [InlineData("owner/repo?state=closed")]
    [InlineData("owner/repo#fragment")]
    [InlineData("owner/repo\\path")]
    [InlineData("owner--name/repository")]
    public async Task Verify_reports_invalid_enabled_github_repository(string repository)
    {
        // Arrange
        using var scenario = await RepoConfigScenario.Initialized();
        scenario.Replace("roadmap/config.json", "\"enabled\": false", $"\"enabled\": true,\n      \"repository\": {JsonSerializer.Serialize(repository)}");

        // Act
        var run = await scenario.Run("verify");

        // Assert
        run.ShouldFail(1, "integrations.github.repository must be shaped as owner/repository when GitHub sync is enabled.");
    }

    [Theory]
    [InlineData("[]", "integrations.github.projectV2 must be a JSON object.")]
    [InlineData("{}", "integrations.github.projectV2.id must be a non-empty string.")]
    [InlineData("{\"id\":\"\",\"owner\":\"owner\",\"number\":1}", "integrations.github.projectV2.id must be a non-empty string.")]
    [InlineData("{\"id\":1,\"owner\":\"owner\",\"number\":1}", "integrations.github.projectV2.id must be a non-empty string.")]
    [InlineData("{\"id\":\"project\",\"owner\":\"\",\"number\":1}", "integrations.github.projectV2.owner must be a valid GitHub owner.")]
    [InlineData("{\"id\":\"project\",\"owner\":\"invalid owner\",\"number\":1}", "integrations.github.projectV2.owner must be a valid GitHub owner.")]
    [InlineData("{\"id\":\"project\",\"owner\":1,\"number\":1}", "integrations.github.projectV2.owner must be a valid GitHub owner.")]
    [InlineData("{\"id\":\"project\",\"owner\":\"owner\",\"number\":0}", "integrations.github.projectV2.number must be a positive integer.")]
    [InlineData("{\"id\":\"project\",\"owner\":\"owner\",\"number\":-1}", "integrations.github.projectV2.number must be a positive integer.")]
    [InlineData("{\"id\":\"project\",\"owner\":\"owner\",\"number\":\"1\"}", "integrations.github.projectV2.number must be a positive integer.")]
    public async Task Verify_reports_invalid_github_project_target_configuration(string projectV2, string expectedError)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", "\"enabled\": false", $"\"enabled\": true,\n      \"repository\": \"owner/repository\",\n      \"projectV2\": {projectV2}");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain(expectedError, StringComparison.Ordinal);
    }

    [Fact]
    public void GitHub_repository_name_accepts_single_hyphenated_owner()
    {
        // Act
        var isValid = RepositoryName.IsValid("owner-name/repository", ForgeKind.GitHub);

        // Assert
        isValid.ShouldBeTrue();
    }

    [Fact]
    public async Task Verify_reports_duplicate_string_array_values_without_cascading_reference_errors()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"dependencies\": []", "\"dependencies\": [\"RM-404\", \"RM-404\"]");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "dependencies contains a duplicate value: RM-404.");
        var unknownDependencyReports = run.Error.Split("Unknown dependency: RM-404.", StringSplitOptions.None).Length - 1;
        unknownDependencyReports.ShouldBe(1);
    }

    [Fact]
    public async Task Verify_reports_non_object_theme_file()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.WriteFile("roadmap/themes/repo-operations.json", "[]");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "roadmap/themes/repo-operations.json: Theme root must be a JSON object.");
    }

    [Fact]
    public async Task Verify_reports_items_when_theme_catalog_is_empty()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.DeleteFile("roadmap/themes/repo-operations.json");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Unknown theme: repo-operations.");
    }

    [Fact]
    public async Task Get_next_unblocked_skips_open_blockers()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"blocks\": []", "\"blocks\": [\"RM-002\"]");
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", RoadmapTestContent.BlockedIssueJson);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\"] }");

        // Act
        var run = await repository.Run("get", "next-unblocked");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("RM-001 | epic", StringComparison.Ordinal);
        run.Output.ShouldNotContain("RM-002 | issue", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_next_work_prioritizes_unblocked_items_that_close_open_blockers()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var epicText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        var standardWork = RoadmapTestContent.UnblockedEnablerJson.Replace("\"order\": 30", "\"order\": 5", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", epicText.Replace("\"blocks\": []", "\"blocks\": [\"RM-002\"]", StringComparison.Ordinal));
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", RoadmapTestContent.BlockedIssueJson);
        repository.Workspace.WriteFile("roadmap/items/RM-003-standard-work.json", standardWork);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-003\", \"RM-001\", \"RM-002\"] }");

        // Act
        var run = await repository.Run("get", "next-work");
        var blockerIndex = run.Output.IndexOf("RM-001 | epic", StringComparison.Ordinal);
        var standardWorkIndex = run.Output.IndexOf("RM-003 | enabler", StringComparison.Ordinal);

        // Assert
        run.ShouldSucceed();
        blockerIndex.ShouldBeGreaterThan(-1);
        standardWorkIndex.ShouldBeGreaterThan(-1);
        blockerIndex.ShouldBeLessThan(standardWorkIndex);
        run.Output.ShouldNotContain("RM-002 | issue", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_next_work_does_not_elevate_items_that_only_unblock_closed_work()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var epicText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        var closedDependent = RoadmapTestContent.BlockedIssueJson.Replace("\"status\": \"ready\"", "\"status\": \"done\"", StringComparison.Ordinal);
        var standardWork = RoadmapTestContent.UnblockedEnablerJson.Replace("\"order\": 30", "\"order\": 5", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", epicText.Replace("\"blocks\": []", "\"blocks\": [\"RM-002\"]", StringComparison.Ordinal));
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", closedDependent);
        repository.Workspace.WriteFile("roadmap/items/RM-003-standard-work.json", standardWork);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-003\", \"RM-001\", \"RM-002\"] }");

        // Act
        var run = await repository.Run("get", "next-work");
        var blockerIndex = run.Output.IndexOf("RM-001 | epic", StringComparison.Ordinal);
        var standardWorkIndex = run.Output.IndexOf("RM-003 | enabler", StringComparison.Ordinal);

        // Assert
        run.ShouldSucceed();
        blockerIndex.ShouldBeGreaterThan(-1);
        standardWorkIndex.ShouldBeGreaterThan(-1);
        standardWorkIndex.ShouldBeLessThan(blockerIndex);
        run.Output.ShouldNotContain("RM-002 | issue", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_next_work_uses_canonical_priority_to_break_blocker_ties()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var epicText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        var higherPriorityBlocker = RoadmapTestContent.UnblockedEnablerJson
            .Replace("\"blocks\": []", "\"blocks\": [\"RM-005\"]", StringComparison.Ordinal)
            .Replace("\"order\": 30", "\"order\": 5", StringComparison.Ordinal);
        var secondDependent = RoadmapTestContent.BlockedIssueJson.Replace("\"id\": \"RM-002\"", "\"id\": \"RM-004\"", StringComparison.Ordinal);
        var thirdDependent = RoadmapTestContent.BlockedIssueJson
            .Replace("\"id\": \"RM-002\"", "\"id\": \"RM-005\"", StringComparison.Ordinal)
            .Replace("\"blockedBy\": [\n    \"RM-001\"\n  ]", "\"blockedBy\": [\n    \"RM-003\"\n  ]", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", epicText.Replace("\"blocks\": []", "\"blocks\": [\"RM-002\", \"RM-004\"]", StringComparison.Ordinal));
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", RoadmapTestContent.BlockedIssueJson);
        repository.Workspace.WriteFile("roadmap/items/RM-003-priority-blocker.json", higherPriorityBlocker);
        repository.Workspace.WriteFile("roadmap/items/RM-004-follow-up.json", secondDependent);
        repository.Workspace.WriteFile("roadmap/items/RM-005-follow-up.json", thirdDependent);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-003\", \"RM-001\", \"RM-002\", \"RM-004\", \"RM-005\"] }");

        // Act
        var run = await repository.Run("get", "next-work");
        var lowerPriorityBlockerIndex = run.Output.IndexOf("RM-001 | epic", StringComparison.Ordinal);
        var higherPriorityBlockerIndex = run.Output.IndexOf("RM-003 | enabler", StringComparison.Ordinal);

        // Assert
        run.ShouldSucceed();
        lowerPriorityBlockerIndex.ShouldBeGreaterThan(-1);
        higherPriorityBlockerIndex.ShouldBeGreaterThan(-1);
        higherPriorityBlockerIndex.ShouldBeLessThan(lowerPriorityBlockerIndex);
    }

    [Fact]
    public async Task Get_blockers_of_lists_direct_blockers()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"blocks\": []", "\"blocks\": [\"RM-002\"]");
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", RoadmapTestContent.BlockedIssueJson);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\"] }");

        // Act
        var run = await repository.Run("get", "blockers-of", "RM-002");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("RM-001 | epic", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_blockers_of_prefixes_unknown_item_error()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();

        // Act
        var run = await repository.Run("get", "blockers-of", "RM-999");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe("repo: Unknown roadmap item id: RM-999\n");
    }

    [Fact]
    public async Task GitHub_sync_returns_clean_error_for_noncaller_cancellation()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        using var initOutput = new InvariantStringWriter();
        using var initError = new InvariantStringWriter();
        using var output = new CancellationThrowingTextWriter();
        using var error = new InvariantStringWriter();
        var actualResult = await RepoConfigToolRunner.Run(["init", "--root", workspace.RootPath], initOutput, initError, workspace.RootPath, TestContext.Current.CancellationToken);
        actualResult.ShouldBe(0);
        RoadmapConfigTestOperations.EnableGitHubSync(workspace);
        var itemText = workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", itemText.Replace("\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [", StringComparison.Ordinal));

        // Act
        var exitCode = await RepoConfigToolRunner.Run(["github", "sync", "--root", workspace.RootPath], output, error, workspace.RootPath, TestContext.Current.CancellationToken);
        var errorText = error.ToString();

        // Assert
        exitCode.ShouldBe(1);
        errorText.ShouldContain("repo: The operation was canceled.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_sync_reports_no_diagnostic_for_caller_cancellation()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        using var initOutput = new InvariantStringWriter();
        using var initError = new InvariantStringWriter();
        using var output = new CancellationThrowingTextWriter();
        using var error = new InvariantStringWriter();
        using var cancellation = new CancellationTokenSource();
        var actualResult = await RepoConfigToolRunner.Run(["init", "--root", workspace.RootPath], initOutput, initError, workspace.RootPath, TestContext.Current.CancellationToken);
        actualResult.ShouldBe(0);
        RoadmapConfigTestOperations.EnableGitHubSync(workspace);
        var itemText = workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", itemText.Replace("\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [", StringComparison.Ordinal));
        await cancellation.CancelAsync();

        // Act
        var exitCode = await RepoConfigToolRunner.Run(["github", "sync", "--root", workspace.RootPath], output, error, workspace.RootPath, cancellation.Token);

        // Assert
        exitCode.ShouldBe(1);
        error.ToString().ShouldBe(string.Empty);
    }

    [Fact]
    public async Task GitHub_sync_preview_reports_no_diagnostic_for_caller_cancellation_during_project_preflight()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        using var initOutput = new InvariantStringWriter();
        using var initError = new InvariantStringWriter();
        using var syncOutput = new InvariantStringWriter();
        using var syncError = new InvariantStringWriter();
        using var cancellation = new CancellationTokenSource();
        var actualResult = await RepoConfigToolRunner.Run(["init", "--root", workspace.RootPath], initOutput, initError, workspace.RootPath, TestContext.Current.CancellationToken);
        actualResult.ShouldBe(0);
        RoadmapConfigTestOperations.EnableGitHubSync(workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(workspace);
        using var handler = new BeforeResponseHttpMessageHandler(
            () => new HttpResponseMessage(HttpStatusCode.OK),
            cancellation.Cancel);
        using var httpClient = new HttpClient(handler);

        // Act
        var exitCode = await RepoConfigToolRunner.Run(["github", "sync", "--root", workspace.RootPath], syncOutput, syncError, workspace.RootPath, httpClient, cancellation.Token);

        // Assert
        exitCode.ShouldBe(1);
        cancellation.IsCancellationRequested.ShouldBeTrue();
        syncOutput.ToString().ShouldBe(string.Empty);
        syncError.ToString().ShouldBe(string.Empty);
    }

    [Fact]
    public async Task GitHub_sync_preview_reports_no_diagnostic_for_caller_cancellation_after_project_fields_are_read()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        using var initOutput = new InvariantStringWriter();
        using var initError = new InvariantStringWriter();
        using var syncOutput = new InvariantStringWriter();
        using var syncError = new InvariantStringWriter();
        using var cancellation = new CancellationTokenSource();
        var actualResult = await RepoConfigToolRunner.Run(["init", "--root", workspace.RootPath], initOutput, initError, workspace.RootPath, TestContext.Current.CancellationToken);
        actualResult.ShouldBe(0);
        RoadmapConfigTestOperations.EnableGitHubSync(workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(workspace);
        var statusOptions = """
            [
              { "id": "proposed", "name": "proposed" },
              { "id": "ready", "name": "ready" },
              { "id": "in-progress", "name": "in_progress" },
              { "id": "done", "name": "done" },
              { "id": "done", "name": "legacy" },
              { "id": "dropped", "name": "dropped" }
            ]
            """;
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"id\": \"project-id\", \"number\": 1, \"owner\": { \"login\": \"owner\" } } } }");
        handler.Enqueue(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new CancellationAfterWriteHttpContent(
                GitHubProjectSyncTestOperations.CompleteProjectFields(statusOptions),
                cancellation.Cancel)
        });
        using var httpClient = new HttpClient(handler);

        // Act
        var exitCode = await RepoConfigToolRunner.Run(["github", "sync", "--root", workspace.RootPath], syncOutput, syncError, workspace.RootPath, httpClient, cancellation.Token);

        // Assert
        exitCode.ShouldBe(1);
        cancellation.IsCancellationRequested.ShouldBeTrue();
        syncOutput.ToString().ShouldBe(string.Empty);
        syncError.ToString().ShouldBe(string.Empty);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_propagates_caller_cancellation_after_project_fields_are_read()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        using var initOutput = new InvariantStringWriter();
        using var initError = new InvariantStringWriter();
        using var cancellation = new CancellationTokenSource();
        var actualResult = await RepoConfigToolRunner.Run(["init", "--root", workspace.RootPath], initOutput, initError, workspace.RootPath, TestContext.Current.CancellationToken);
        actualResult.ShouldBe(0);
        RoadmapConfigTestOperations.EnableGitHubSync(workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(workspace);
        var statusOptions = """
            [
              { "id": "proposed", "name": "proposed" },
              { "id": "ready", "name": "ready" },
              { "id": "in-progress", "name": "in_progress" },
              { "id": "done", "name": "done" },
              { "id": "done", "name": "legacy" },
              { "id": "dropped", "name": "dropped" }
            ]
            """;
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"id\": \"project-id\", \"number\": 1, \"owner\": { \"login\": \"owner\" } } } }");
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubSyncTestResponseFactory.IssueMetadata(997));
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        handler.Enqueue(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new CancellationAfterWriteHttpContent(
                GitHubProjectSyncTestOperations.CompleteProjectFields(statusOptions),
                cancellation.Cancel)
        });
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(workspace.RootPath), connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(cancellation.Token);
        var exception = await action.ShouldThrow<OperationCanceledException>();

        // Assert
        exception.CancellationToken.ShouldBe(cancellation.Token);
    }

    [Fact]
    public async Task GitHub_sync_preview_reports_mapped_issues_without_network()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");

        // Act
        var run = await repository.Run("github", "sync");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("preview: sync labels for owner/repository#997 from RM-001", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_requires_a_token_for_authenticated_sync()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var connection = GitHubConnections.FromEnvironment(null, "sync");
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);
        using var ghTokenScope = new EnvironmentVariableScope("GH_TOKEN", null);
        using var gitHubTokenScope = new EnvironmentVariableScope("GITHUB_TOKEN", null);

        // Act
        var action = (Func<Task>)(async () => await syncer.Apply(TestContext.Current.CancellationToken));
        var exception = await action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("Set GH_TOKEN or GITHUB_TOKEN before running authenticated GitHub sync.");
    }

    [Fact]
    public async Task GitHub_import_requires_a_token_for_authenticated_import()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapIntakeTestOperations.Configure(
            repository.Workspace,
            """
            {
              "repository": "owner/repository",
              "snapshotDigest": "0000000000000000000000000000000000000000000000000000000000000000",
              "mechanicalPriorityOverride": {
                "firstItemNumber": 18,
                "reach": 1,
                "impact": "1 plus direct open blockers, capped at impactCap.",
                "impactCap": 5,
                "confidence": 0.1,
                "effort": { "type: epic": 8, "type: feature": 5, "type: enabler": 3, "type: docs": 2, "type: chore": 2, "default": 3 },
                "order": "Existing reviewed orders remain first; imported work uses topological order, score descending, then canonical ID."
              },
              "blockerEdges": [],
              "closedItemTransitions": [],
              "directCanonicalPrimaries": [],
              "childrenOfCanonicalPrimaries": [],
              "unmappedStructuralRoots": [],
              "needsHuman": [],
              "integrity": {
                "expectedIssueCount": 0,
                "expectedDirectCanonicalPrimaryCount": 0,
                "expectedChildrenOfCanonicalPrimaryCount": 0,
                "expectedUnmappedStructuralRootCount": 0,
                "expectedNeedsHumanCount": 0,
                "expectedBlockerEdgeCount": 0,
                "dispositionsAreDisjoint": true,
                "dispositionsCoverSnapshot": true
              }
            }
            """);
        using var ghTokenScope = new EnvironmentVariableScope("GH_TOKEN", null);
        using var gitHubTokenScope = new EnvironmentVariableScope("GITHUB_TOKEN", null);

        // Act
        var run = await repository.Run("github", "import");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe("repo: Set GH_TOKEN or GITHUB_TOKEN before running authenticated GitHub import.\n");
    }

    [Fact]
    public async Task GitHub_sync_preview_preflights_existing_project_membership_without_mutating()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectPreflight(
            handler,
            GitHubProjectSyncTestOperations.ProjectFieldsWithValidStatus("""{ "id": "order", "name": "Roadmap order", "dataType": "NUMBER" }"""),
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("preview: GitHub Project 1 already contains owner/repository#997", StringComparison.Ordinal);
        run.Output.ShouldContain("preview: set owner/repository#997 Project field Roadmap order to 10", StringComparison.Ordinal);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_sync_preview_defers_field_writes_until_missing_project_membership_is_added()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueMissingProjectPreflight(
            handler,
            GitHubProjectSyncTestOperations.ProjectFieldsWithValidStatus("""{ "id": "order", "name": "Roadmap order", "dataType": "NUMBER" }"""));
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("preview: add owner/repository#997 to GitHub Project 1", StringComparison.Ordinal);
        run.Output.ShouldContain("preview: set owner/repository#997 Project field Roadmap order to 10 after adding it", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(4);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_sync_preview_blocks_project_proposals_for_invalid_noncurrent_status_options()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        var statusOptions = """
            [
              { "id": "proposed", "name": "proposed" },
              { "id": "ready", "name": "ready" },
              { "id": "in-progress", "name": "in_progress" },
              { "id": "done", "name": "done" },
              { "id": "done", "name": "legacy" },
              { "id": "dropped", "name": "dropped" }
            ]
            """;
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"id\": \"project-id\", \"number\": 1, \"owner\": { \"login\": \"owner\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubProjectSyncTestOperations.CompleteProjectFields(statusOptions));
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"repository\": { \"issue\": { \"id\": \"issue-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"items\": { \"nodes\": [], \"pageInfo\": { \"hasNextPage\": false, \"endCursor\": null } } } } }");
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("preview: skipped projection of owner/repository#997 to GitHub Project 1 because Roadmap status cannot be projected from roadmap source", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(2);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_sync_preview_rejects_an_unverified_project_target_without_mutating()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"id\": \"project-id\", \"number\": 2, \"owner\": { \"login\": \"owner\" } } } }");
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldFail(1, "Configured GitHub Project target could not be verified.");
        handler.Requests.Count.ShouldBe(1);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_sync_preview_reports_project_value_conflicts_without_mutating()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectPreflight(
            handler,
            GitHubProjectSyncTestOperations.ProjectFieldsWithValidStatus("""{ "id": "order", "name": "Roadmap order", "dataType": "NUMBER" }"""),
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [{ \"number\": 11, \"field\": { \"id\": \"order\", \"name\": \"Roadmap order\" } }] } } } }");
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("drift: owner/repository#997 Project field Roadmap order cannot be projected from roadmap source", StringComparison.Ordinal);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_sync_preview_sanitizes_transport_failures()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = TestHttpMessageHandler.FromException(new HttpRequestException("ghp_test_token"));
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldFail(1, "repo: GitHub sync request failed.");
        run.Error.ShouldNotContain("ghp_test_token", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_sync_preview_preflights_project_schema_without_issue_mappings()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"id\": \"project-id\", \"number\": 1, \"owner\": { \"login\": \"owner\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"fields\": { \"nodes\": [] } } } }");
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("No roadmap items have GitHub issue mappings or explicit creation requests.", StringComparison.Ordinal);
        run.Output.ShouldContain("preview: GitHub Project 1 field Roadmap order cannot be projected from roadmap source", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(2);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_sync_preview_preflights_project_schema_for_issue_creation_intents()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": \"create\" } },\n  \"labels\": [");
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"id\": \"project-id\", \"number\": 1, \"owner\": { \"login\": \"owner\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"fields\": { \"nodes\": [] } } } }");
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("preview: create GitHub issue for owner/repository from RM-001", StringComparison.Ordinal);
        run.Output.ShouldContain("preview: GitHub Project 1 field Roadmap order cannot be projected from roadmap source", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(2);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("[{ \"id\": \"\", \"name\": \"proposed\" }, { \"id\": \"\", \"name\": \"ready\" }, { \"id\": \"\", \"name\": \"in_progress\" }, { \"id\": \"\", \"name\": \"done\" }, { \"id\": \"\", \"name\": \"dropped\" }]")]
    [InlineData("""
        [
          { "id": "proposed", "name": "proposed" },
          { "id": "duplicate", "name": "proposed" },
          { "id": "ready", "name": "ready" },
          { "id": "in-progress", "name": "in_progress" },
          { "id": "done", "name": "done" },
          { "id": "dropped", "name": "dropped" }
        ]
        """)]
    [InlineData("""
        [
          { "id": "shared", "name": "proposed" },
          { "id": "shared", "name": "ready" },
          { "id": "in-progress", "name": "in_progress" },
          { "id": "done", "name": "done" },
          { "id": "dropped", "name": "dropped" }
        ]
        """)]
    public async Task GitHub_sync_preview_rejects_unaddressable_or_ambiguous_status_options(string statusOptions)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"id\": \"project-id\", \"number\": 1, \"owner\": { \"login\": \"owner\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubProjectSyncTestOperations.CompleteProjectFields(statusOptions));
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("preview: GitHub Project 1 field Roadmap status cannot be projected from roadmap source", StringComparison.Ordinal);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task Verify_reports_stale_order_file()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-404\"] }");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Unknown ordered item: RM-404.");
        run.Error.ShouldContain("Missing ordered item: RM-001.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_sync_preview_respects_disabled_integration()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();

        // Act
        var run = await repository.Run("github", "sync");

        // Assert
        run.ShouldFail(1, "GitHub sync is disabled in roadmap/config.json.");
    }

    [Fact]
    public async Task GitHub_sync_preview_defaults_to_disabled_when_enabled_is_missing()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/config.json", "      \"enabled\": false,\n", string.Empty);

        // Act
        var run = await repository.Run("github", "sync");

        // Assert
        run.ShouldFail(1, "GitHub sync is disabled in roadmap/config.json.");
    }

    [Fact]
    public async Task Verify_reports_duplicate_github_issue_mappings()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", RoadmapTestContent.IssueWithGitHubMappingJson);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\"] }");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Duplicate GitHub issue mapping: 997.");
    }

    [Fact]
    public async Task Verify_reports_unknown_theme()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"theme\": \"repo-operations\"", "\"theme\": \"missing-theme\"");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Unknown theme: missing-theme.");
    }

    [Fact]
    public async Task Verify_reports_missing_theme_without_unknown_theme_cascade()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "  \"theme\": \"repo-operations\",\n", string.Empty);

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "Missing required string property: theme.");
        run.Error.ShouldNotContain("Unknown theme:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_reports_non_object_order_file()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.WriteFile("roadmap/order.json", "[]");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "order.json root must be a JSON object.");
        run.Error.ShouldNotContain("repo:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_reports_malformed_JSON_files_with_paths()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.WriteFile("roadmap/config.json", "{");
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", "{");
        repository.Workspace.WriteFile("roadmap/themes/repo-operations.json", "{");
        repository.Workspace.WriteFile("roadmap/order.json", "{");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "roadmap/config.json: Invalid JSON:");
        run.Error.ShouldContain("roadmap/items/RM-001-roadmap-gitops.json: Invalid JSON:", StringComparison.Ordinal);
        run.Error.ShouldContain("roadmap/themes/repo-operations.json: Invalid JSON:", StringComparison.Ordinal);
        run.Error.ShouldContain("roadmap/order.json: Invalid JSON:", StringComparison.Ordinal);
        run.Error.ShouldNotContain("repo:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_reports_order_file_sequence_mismatch()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", RoadmapTestContent.HigherPriorityIssueJson);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\"] }");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "order.json items must match priority order: order ascending, score descending, then id.");
    }

    [Fact]
    public async Task Verify_order_file_uses_priority_tiebreakers()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var tiedItem = RoadmapTestContent.HigherPriorityIssueJson
            .Replace("\"id\": \"RM-002\"", "\"id\": \"RM-000\"", StringComparison.Ordinal)
            .Replace("\"order\": 5", "\"order\": 10", StringComparison.Ordinal)
            .Replace("\"reach\": 10", "\"reach\": 1", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-000-follow-up.json", tiedItem);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-000\"] }");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldSucceed();
    }

    [Fact]
    public async Task Verify_reports_blocked_by_cycles()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var epicText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", epicText
            .Replace("\"blockedBy\": []", "\"blockedBy\": [\"RM-002\"]", StringComparison.Ordinal)
            .Replace("\"blocks\": []", "\"blocks\": [\"RM-002\"]", StringComparison.Ordinal));
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", RoadmapTestContent.BlockedIssueJson
            .Replace("\"blocks\": []", "\"blocks\": [\"RM-001\"]", StringComparison.Ordinal));
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\"] }");

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "blockedBy cycle includes");
    }

    [Fact]
    public async Task Get_next_priority_orders_items_by_order_score_and_ID()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var defaultItem = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        var lowerScoreItem = RoadmapTestContent.HigherPriorityIssueJson
            .Replace("\"id\": \"RM-002\"", "\"id\": \"RM-000\"", StringComparison.Ordinal)
            .Replace("\"order\": 5", "\"order\": 10", StringComparison.Ordinal)
            .Replace("\"reach\": 10", "\"reach\": 1", StringComparison.Ordinal);
        var sameScoreItem = defaultItem
            .Replace("\"id\": \"RM-001\"", "\"id\": \"RM-002\"", StringComparison.Ordinal)
            .Replace("Establish GitOps roadmap and repo configuration tooling", "Same score follow-up", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-000-follow-up.json", lowerScoreItem);
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", sameScoreItem);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\", \"RM-000\"] }");

        // Act
        var run = await repository.Run("get", "next-priority", "--limit", "3");
        var firstIndex = run.Output.IndexOf("RM-001 |", StringComparison.Ordinal);
        var secondIndex = run.Output.IndexOf("RM-002 |", StringComparison.Ordinal);
        var thirdIndex = run.Output.IndexOf("RM-000 |", StringComparison.Ordinal);

        // Assert
        run.ShouldSucceed();
        firstIndex.ShouldBeGreaterThan(-1);
        secondIndex.ShouldBeGreaterThan(-1);
        thirdIndex.ShouldBeGreaterThan(-1);
        firstIndex.ShouldBeLessThan(secondIndex);
        secondIndex.ShouldBeLessThan(thirdIndex);
    }

    [Fact]
    public async Task Get_next_blockers_orders_equal_blockers_by_ID()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var defaultItem = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        var laterId = defaultItem
            .Replace("\"id\": \"RM-001\"", "\"id\": \"RM-003\"", StringComparison.Ordinal)
            .Replace("\"type\": \"epic\"", "\"type\": \"blocker\"", StringComparison.Ordinal);
        var earlierId = defaultItem
            .Replace("\"id\": \"RM-001\"", "\"id\": \"RM-002\"", StringComparison.Ordinal)
            .Replace("\"type\": \"epic\"", "\"type\": \"blocker\"", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/a-blocker.json", laterId);
        repository.Workspace.WriteFile("roadmap/items/b-blocker.json", earlierId);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\", \"RM-003\"] }");

        // Act
        var run = await repository.Run("get", "next-blockers", "--limit", "2");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith("RM-002 | blocker", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_low_hanging_fruit_orders_equal_items_by_ID()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var defaultItem = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        var laterId = defaultItem
            .Replace("\"id\": \"RM-001\"", "\"id\": \"RM-003\"", StringComparison.Ordinal)
            .Replace("\"type\": \"epic\"", "\"type\": \"issue\"", StringComparison.Ordinal);
        var earlierId = defaultItem
            .Replace("\"id\": \"RM-001\"", "\"id\": \"RM-002\"", StringComparison.Ordinal)
            .Replace("\"type\": \"epic\"", "\"type\": \"issue\"", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/a-issue.json", laterId);
        repository.Workspace.WriteFile("roadmap/items/b-issue.json", earlierId);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\", \"RM-003\"] }");

        // Act
        var run = await repository.Run("get", "low-hanging-fruit", "--type", "issue", "--limit", "2");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith("RM-002 | issue", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_pareto_orders_equal_score_and_effort_by_order_then_ID()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var defaultItem = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        var items = new[]
        {
            (FileName: "a-issue.json", Id: "RM-002", Order: 20),
            (FileName: "b-issue.json", Id: "RM-003", Order: 10),
            (FileName: "c-issue.json", Id: "RM-006", Order: 10),
            (FileName: "d-issue.json", Id: "RM-004", Order: 30),
            (FileName: "e-issue.json", Id: "RM-005", Order: 40),
            (FileName: "f-issue.json", Id: "RM-007", Order: 50)
        };
        foreach (var item in items)
        {
            var itemText = defaultItem
                .Replace("\"id\": \"RM-001\"", $"\"id\": \"{item.Id}\"", StringComparison.Ordinal)
                .Replace("\"type\": \"epic\"", "\"type\": \"issue\"", StringComparison.Ordinal)
                .Replace("\"order\": 10", $"\"order\": {item.Order}", StringComparison.Ordinal);
            repository.Workspace.WriteFile($"roadmap/items/{item.FileName}", itemText);
        }

        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-003\", \"RM-006\", \"RM-002\", \"RM-004\", \"RM-005\", \"RM-007\"] }");

        // Act
        var run = await repository.Run("get", "pareto", "--type", "issue", "--limit", "2");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldStartWith("RM-003 | issue", StringComparison.Ordinal);
        run.Output.ShouldContain("RM-006 | issue", StringComparison.Ordinal);
        run.Output.ShouldNotContain("RM-002 | issue", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_pareto_limit_uses_unblocked_open_items()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"blocks\": []", "\"blocks\": [\"RM-003\", \"RM-004\", \"RM-005\", \"RM-006\"]");
        var unblockedItem = RoadmapTestContent.UnblockedEnablerJson.Replace("\"id\": \"RM-003\"", "\"id\": \"RM-002\"", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-002-enabler.json", unblockedItem);
        for (var index = 3; index <= 6; index++)
        {
            var blockedItem = RoadmapTestContent.BlockedIssueJson
                .Replace("\"id\": \"RM-002\"", $"\"id\": \"RM-00{index}\"", StringComparison.Ordinal)
                .Replace("\"order\": 20", $"\"order\": {index * 10 + 10}", StringComparison.Ordinal);
            repository.Workspace.WriteFile($"roadmap/items/RM-00{index}-blocked.json", blockedItem);
        }

        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\", \"RM-003\", \"RM-004\", \"RM-005\", \"RM-006\"] }");

        // Act
        var run = await repository.Run("get", "pareto", "--limit", "10");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("RM-002 |", StringComparison.Ordinal);
        run.Output.ShouldNotContain("RM-001 |", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_preview_orders_mapped_items_by_priority()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");
        var followUpItem = RoadmapTestContent.HigherPriorityIssueJson
            .Replace("\"id\": \"RM-002\"", "\"id\": \"RM-000\"", StringComparison.Ordinal)
            .Replace("\"order\": 5", "\"order\": 10", StringComparison.Ordinal)
            .Replace("\"reach\": 10", "\"reach\": 1", StringComparison.Ordinal)
            .Replace("\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 998 } },\n  \"labels\": [", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-000-follow-up.json", followUpItem);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-000\"] }");
        using var connection = GitHubConnections.FromEnvironment(null, "sync");
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Preview(TestContext.Current.CancellationToken);

        // Assert
        result.Messages[0].ShouldBe("preview: sync labels for owner/repository#997 from RM-001");
        result.Messages[1].ShouldBe("preview: sync labels for owner/repository#998 from RM-000");
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_syncs_labels_after_confirming_the_mapping_is_not_a_pull_request()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubSyncTestResponseFactory.IssueMetadata(997));
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("updated labels for owner/repository#997 from RM-001");
        handler.Requests.Count.ShouldBe(3);
        handler.Requests[0].Method.ShouldBe(HttpMethod.Get);
        handler.Requests[0].PathAndQuery.ShouldBe("/repos/owner/repository/pulls/997");
        handler.Requests[1].Method.ShouldBe(HttpMethod.Get);
        handler.Requests[1].PathAndQuery.ShouldBe("/repos/owner/repository/issues/997");
        handler.Requests[2].Method.ShouldBe(HttpMethod.Post);
        handler.Requests[2].PathAndQuery.ShouldBe("/repos/owner/repository/issues/997/labels");
        handler.Requests.ShouldNotContain(request => request.Method == HttpMethod.Patch);
        handler.Requests[2].Body.ShouldNotBeNull();
        handler.Requests[2].Body.ShouldContain("area: tooling", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_preview_describes_explicit_issue_creation_without_HTTP()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": \"create\" } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        var result = await syncer.Preview(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("preview: create GitHub issue for owner/repository from RM-001");
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_reports_extra_github_labels_without_removing_them()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubSyncTestResponseFactory.IssueMetadata(labels: "[{ \"name\": \"AREA: TOOLING\" }, { \"name\": \"manual\" }]"));
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("drift: owner/repository#997 has extra GitHub label manual");
        result.Messages.ShouldNotContain("drift: owner/repository#997 has extra GitHub label AREA: TOOLING");
        handler.Requests.ShouldNotContain(request => request.Method == HttpMethod.Delete || request.Method == HttpMethod.Patch || request.Method == HttpMethod.Put);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_creates_and_persists_an_explicit_issue_mapping()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": \"create\" } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.Created, "{ \"number\": 1200 }");
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubSyncTestResponseFactory.IssueMetadata(1200));
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);
        var persistedItem = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");

        // Assert
        result.Messages.ShouldContain("created owner/repository#1200 from RM-001");
        persistedItem.ShouldContain("\"issue\": 1200", StringComparison.Ordinal);
        handler.Requests[0].Method.ShouldBe(HttpMethod.Post);
        handler.Requests[0].PathAndQuery.ShouldBe("/repos/owner/repository/issues");
        handler.Requests[0].Body.ShouldNotBeNull();
        handler.Requests[0].Body.ShouldContain("Establish GitOps roadmap and repo configuration tooling", StringComparison.Ordinal);
        handler.Requests[0].Body.ShouldContain("area: tooling", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_adopts_a_mapping_persisted_after_project_load()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": \"create\" } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json").Replace("\"issue\": \"create\"", "\"issue\": 1200", StringComparison.Ordinal));
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubSyncTestResponseFactory.IssueMetadata(1200));
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldNotContain("created owner/repository#1200 from RM-001");
        handler.Requests.ShouldNotContain(request => request.Method == HttpMethod.Post && request.PathAndQuery == "/repos/owner/repository/issues");
        handler.Requests.ShouldContain(request => request.PathAndQuery == "/repos/owner/repository/issues/1200/labels");
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_does_not_overwrite_a_mapping_changed_during_issue_creation()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": \"create\" } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new BeforeResponseHttpMessageHandler(
            () => new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = new StringContent("{ \"number\": 1200 }")
            },
            () => repository.Workspace.WriteFile(
                "roadmap/items/RM-001-roadmap-gitops.json",
                repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json").Replace("\"issue\": \"create\"", "\"issue\": 1300", StringComparison.Ordinal)));
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(TestContext.Current.CancellationToken);
        var exception = await action.ShouldThrow<InvalidOperationException>();
        var persistedItem = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");

        // Assert
        exception.Message.ShouldContain("GitHub issue #1200 was created but its roadmap mapping changed", StringComparison.Ordinal);
        persistedItem.ShouldContain("\"issue\": 1300", StringComparison.Ordinal);
        persistedItem.ShouldNotContain("\"issue\": 1200", StringComparison.Ordinal);
        File.Exists(Path.Combine(repository.RootPath, "roadmap/items/RM-001-roadmap-gitops.json.lock")).ShouldBeTrue();
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_keeps_create_intent_when_issue_creation_fails()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": \"create\" } },\n  \"labels\": [");
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.UnprocessableEntity, "{}");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(TestContext.Current.CancellationToken);
        var exception = await action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("GitHub issue creation failed: HTTP 422 (request validation failed).");
        repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json").ShouldContain("\"issue\": \"create\"", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(1);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_retains_the_creation_lock_after_an_ambiguous_server_failure()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": \"create\" } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.InternalServerError, "{}");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(TestContext.Current.CancellationToken);
        var exception = await action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("GitHub issue creation failed: HTTP 500.");
        var lockPath = Path.Combine(repository.RootPath, "roadmap/items/RM-001-roadmap-gitops.json.lock");
        File.Exists(lockPath).ShouldBeTrue();
        using var retryHandler = new TestHttpMessageHandler();
        using var retryHttpClient = new HttpClient(retryHandler);
        using var retryHttpClientConnection = new GitHubConnection(retryHttpClient);
        var retrySyncer = new GitHubRoadmapSyncer(project, retryHttpClientConnection);
        Func<Task> retry = async () => await retrySyncer.Apply(TestContext.Current.CancellationToken);
        await retry.ShouldThrow<InvalidOperationException>();
        retryHandler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_preview_describes_conditional_project_membership()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/config.json", "\"sourceOfTruth\": \"projection\"", "\"sourceOfTruth\": \"projection\",\n      \"projectV2\": { \"id\": \"project-id\", \"owner\": \"OWNER\", \"number\": 1 }");
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectPreflight(
            handler,
            "{ \"data\": { \"node\": { \"fields\": { \"nodes\": [] } } } }",
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Preview(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("preview: ensure owner/repository#997 is in GitHub Project 1");
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_adds_mapped_issue_to_configured_project_once()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/config.json", "\"sourceOfTruth\": \"projection\"", "\"sourceOfTruth\": \"projection\",\n      \"projectV2\": { \"id\": \"project-id\", \"owner\": \"owner\", \"number\": 1 }");
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"id\": \"project-id\", \"number\": 1, \"owner\": { \"login\": \"owner\" } } } }");
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubSyncTestResponseFactory.IssueMetadata(997));
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubProjectSyncTestOperations.CompleteProjectFields("""
            [
              { "id": "proposed", "name": "proposed" },
              { "id": "ready", "name": "ready" },
              { "id": "in-progress", "name": "in_progress" },
              { "id": "done", "name": "done" },
              { "id": "dropped", "name": "dropped" }
            ]
            """));
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"repository\": { \"issue\": { \"id\": \"issue-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"items\": { \"nodes\": [], \"pageInfo\": { \"hasNextPage\": false, \"endCursor\": null } } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"addProjectV2ItemById\": { \"item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("projected owner/repository#997 to GitHub Project 1");
        handler.Requests.ShouldContain(request => request.PathAndQuery == "/graphql" && request.Method == HttpMethod.Post);
        handler.Requests.ShouldContain(request => request.Body?.Contains("singleSelectOptionId", StringComparison.Ordinal) == true);
        handler.Requests.ShouldContain(request => request.PathAndQuery == "/repos/owner/repository/issues/997/labels" && request.Method == HttpMethod.Post);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_skips_mapped_items_without_labels()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        var itemText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        var mappedItem = itemText
            .Replace("\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [", StringComparison.Ordinal)
            .Replace("\"labels\": [\n    \"area: tooling\",\n    \"configuration\",\n    \"documentation\"\n  ]", "\"labels\": []", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", mappedItem);
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubSyncTestResponseFactory.IssueMetadata(997));
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("skipped owner/repository#997 from RM-001 because it has no labels");
        handler.Requests.Count.ShouldBe(2);
        handler.Requests.ShouldNotContain(request => request.Method == HttpMethod.Post);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "GitHub pull request check failed for #997: HTTP 401 (authentication required).")]
    [InlineData(HttpStatusCode.Forbidden, "GitHub pull request check failed for #997: HTTP 403 (access denied or rate limited).")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "GitHub pull request check failed for #997: HTTP 422 (request validation failed).")]
    [InlineData(HttpStatusCode.TooManyRequests, "GitHub pull request check failed for #997: HTTP 429 (rate limited).")]
    [InlineData(HttpStatusCode.BadGateway, "GitHub pull request check failed for #997: HTTP 502.")]
    public async Task GitHub_roadmap_syncer_apply_uses_safe_status_hints_for_pull_request_check_failures(HttpStatusCode statusCode, string expectedMessage)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        handler.Enqueue(GitHubSyncTestResponseFactory.UntrustedError(statusCode));
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(TestContext.Current.CancellationToken);
        var exception = await action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(expectedMessage);
        exception.Message.ShouldNotContain("ghp_reason_token", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("ghp_body_token", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("ghp_header_token", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(1);
        handler.Requests[0].Method.ShouldBe(HttpMethod.Get);
        handler.Requests[0].PathAndQuery.ShouldBe("/repos/owner/repository/pulls/997");
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_does_not_expose_remote_details_for_label_failure()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubSyncTestResponseFactory.IssueMetadata(997));
        handler.Enqueue(GitHubSyncTestResponseFactory.UntrustedError(HttpStatusCode.UnprocessableEntity));
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(TestContext.Current.CancellationToken);
        var exception = await action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("GitHub label sync failed for #997: HTTP 422 (request validation failed).");
        exception.Message.ShouldNotContain("ghp_reason_token", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("ghp_body_token", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("ghp_header_token", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(3);
        handler.Requests[2].Method.ShouldBe(HttpMethod.Post);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_rejects_pull_request_mappings()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(TestContext.Current.CancellationToken);
        var exception = await action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("points to a pull request", StringComparison.Ordinal);
        handler.Requests.Count.ShouldBe(1);
        handler.Requests[0].Method.ShouldBe(HttpMethod.Get);
        handler.Requests[0].PathAndQuery.ShouldBe("/repos/owner/repository/pulls/997");
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_reports_empty_mapping_and_create_request_filter()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("No roadmap items have GitHub issue mappings or explicit creation requests.");
        result.Messages.Count.ShouldBe(1);
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_blocks_project_projection_when_roadmap_status_field_is_missing()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectItem(
            handler,
            "{ \"data\": { \"node\": { \"fields\": { \"nodes\": [] } } } }",
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("skipped projection of owner/repository#997 to GitHub Project 1 because Roadmap status cannot be projected from roadmap source");
        result.Messages.ShouldContain("drift: owner/repository#997 Project field Roadmap status cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_reports_number_conflicts_without_overwriting_the_project_value()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectItem(
            handler,
            GitHubProjectSyncTestOperations.ProjectFieldsWithValidStatus("""{ "id": "order", "name": "Roadmap order", "dataType": "NUMBER" }"""),
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [{ \"number\": 11, \"field\": { \"id\": \"order\", \"name\": \"Roadmap order\" } }, { \"optionId\": \"ready\", \"field\": { \"id\": \"status\", \"name\": \"Roadmap status\" } }] } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("drift: owner/repository#997 Project field Roadmap order cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("updateProjectV2ItemFieldValue", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_tolerates_project_number_float_round_trips()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectItem(
            handler,
            GitHubProjectSyncTestOperations.ProjectFieldsWithValidStatus("""{ "id": "confidence", "name": "RICE confidence", "dataType": "NUMBER" }"""),
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [{ \"number\": 0.8000005, \"field\": { \"id\": \"confidence\", \"name\": \"RICE confidence\" } }, { \"optionId\": \"ready\", \"field\": { \"id\": \"status\", \"name\": \"Roadmap status\" } }] } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldNotContain("drift: owner/repository#997 Project field RICE confidence cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("updateProjectV2ItemFieldValue", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_reports_status_conflicts_without_overwriting_the_project_value()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectItem(
            handler,
            GitHubProjectSyncTestOperations.ProjectFieldsWithValidStatus(string.Empty),
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [{ \"optionId\": \"done\", \"field\": { \"id\": \"status\", \"name\": \"Roadmap status\" } }] } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("drift: owner/repository#997 Project field Roadmap status cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("updateProjectV2ItemFieldValue", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_reports_text_conflicts_without_overwriting_the_project_value()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectItem(
            handler,
            GitHubProjectSyncTestOperations.ProjectFieldsWithValidStatus("""{ "id": "tags", "name": "Roadmap tags", "dataType": "TEXT" }"""),
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [{ \"text\": \"manual\", \"field\": { \"id\": \"tags\", \"name\": \"Roadmap tags\" } }, { \"optionId\": \"ready\", \"field\": { \"id\": \"status\", \"name\": \"Roadmap status\" } }] } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("drift: owner/repository#997 Project field Roadmap tags cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("updateProjectV2ItemFieldValue", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_reports_missing_status_options_without_mutating_the_project()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectItem(
            handler,
            "{ \"data\": { \"node\": { \"fields\": { \"nodes\": [{ \"id\": \"status\", \"name\": \"Roadmap status\", \"dataType\": \"SINGLE_SELECT\", \"options\": [{ \"id\": \"planned\", \"name\": \"planned\" }] }] } } } }",
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("drift: owner/repository#997 Project field Roadmap status cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("updateProjectV2ItemFieldValue", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("""
        { "data": { "node": { "fields": { "nodes": [] } } } }
        """)]
    [InlineData("""
        { "data": { "node": { "fields": { "nodes": [
          { "id": "status-a", "name": "Roadmap status", "dataType": "SINGLE_SELECT" },
          { "id": "status-b", "name": "Roadmap status", "dataType": "SINGLE_SELECT" }
        ] } } } }
        """)]
    [InlineData("""
        { "data": { "node": { "fields": { "nodes": [
          { "id": "", "name": "Roadmap status", "dataType": "SINGLE_SELECT" }
        ] } } } }
        """)]
    [InlineData("""
        { "data": { "node": { "fields": { "nodes": [
          { "id": "status", "name": "Roadmap status", "dataType": "TEXT" }
        ] } } } }
        """)]
    public async Task GitHub_roadmap_syncer_apply_blocks_invalid_required_status_schema_before_project_mutations(string projectFields)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueMissingProjectItem(
            handler,
            projectFields,
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("skipped projection of owner/repository#997 to GitHub Project 1 because Roadmap status cannot be projected from roadmap source");
        result.Messages.ShouldContain("drift: owner/repository#997 Project field Roadmap status cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("""
        [
          { "id": "ready-a", "name": "ready" },
          { "id": "ready-b", "name": "ready" }
        ]
        """)]
    [InlineData("""
        [
          { "id": "ready", "name": "ready" },
          { "id": "ready", "name": "legacy" }
        ]
        """)]
    public async Task GitHub_roadmap_syncer_apply_reports_ambiguous_status_options_without_mutating_the_project(string statusOptions)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        var projectFields = $$"""
            { "data": { "node": { "fields": { "nodes": [
              { "id": "status", "name": "Roadmap status", "dataType": "SINGLE_SELECT", "options": {{statusOptions}} }
            ] } } } }
            """;
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectItem(
            handler,
            projectFields,
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("drift: owner/repository#997 Project field Roadmap status cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("updateProjectV2ItemFieldValue", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_prevalidates_noncurrent_status_options_before_project_mutations()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        var statusOptions = """
            [
              { "id": "proposed", "name": "proposed" },
              { "id": "ready", "name": "ready" },
              { "id": "in-progress", "name": "in_progress" },
              { "id": "done", "name": "done" },
              { "id": "done", "name": "legacy" },
              { "id": "dropped", "name": "dropped" }
            ]
            """;
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueMissingProjectItem(
            handler,
            GitHubProjectSyncTestOperations.CompleteProjectFields(statusOptions),
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        for (var updateIndex = 0; updateIndex < 10; updateIndex++)
        {
            handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        }

        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("skipped projection of owner/repository#997 to GitHub Project 1 because Roadmap status cannot be projected from roadmap source");
        result.Messages.ShouldContain("drift: owner/repository#997 Project field Roadmap status cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_continues_compatible_field_mutations_when_nonstatus_fields_are_missing()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"id\": \"project-id\", \"number\": 1, \"owner\": { \"login\": \"owner\" } } } }");
        handler.EnqueueJson(HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, GitHubSyncTestResponseFactory.IssueMetadata(997));
        handler.EnqueueJson(HttpStatusCode.OK, "{}");
        handler.EnqueueJson(HttpStatusCode.OK, """
            { "data": { "node": { "fields": { "nodes": [
              { "id": "order", "name": "Roadmap order", "dataType": "NUMBER" },
              { "id": "status", "name": "Roadmap status", "dataType": "SINGLE_SELECT", "options": [
                { "id": "proposed", "name": "proposed" },
                { "id": "ready", "name": "ready" },
                { "id": "in-progress", "name": "in_progress" },
                { "id": "done", "name": "done" },
                { "id": "dropped", "name": "dropped" }
              ] }
            ] } } } }
            """);
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"repository\": { \"issue\": { \"id\": \"issue-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"items\": { \"nodes\": [], \"pageInfo\": { \"hasNextPage\": false, \"endCursor\": null } } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"addProjectV2ItemById\": { \"item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("projected owner/repository#997 to GitHub Project 1");
        result.Messages.ShouldContain("drift: owner/repository#997 Project field RICE reach cannot be projected from roadmap source");
        handler.Requests.ShouldContain(request =>
            request.Body?.Contains(
                "addProjectV2ItemById",
                StringComparison.Ordinal) == true);
        handler.Requests.Count(request => request.Body?.Contains("updateProjectV2ItemFieldValue", StringComparison.Ordinal) == true).ShouldBe(2);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_skips_numeric_project_fields_for_untriaged_items()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        repository.Workspace.WriteFile("roadmap/items/RM-002-untriaged.json", RoadmapTestContent.UntriagedIssueJson);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueMissingProjectItem(
            handler,
            GitHubProjectSyncTestOperations.CompleteProjectFields("""
                [
                  { "id": "proposed", "name": "proposed" },
                  { "id": "ready", "name": "ready" },
                  { "id": "in-progress", "name": "in_progress" },
                  { "id": "done", "name": "done" },
                  { "id": "dropped", "name": "dropped" }
                ]
                """),
            """
            { "data": { "node": { "fieldValues": { "nodes": [
              { "number": 10, "field": { "id": "order", "name": "Roadmap order" } },
              { "number": 10, "field": { "id": "reach", "name": "RICE reach" } },
              { "number": 3, "field": { "id": "impact", "name": "RICE impact" } },
              { "number": 0.8, "field": { "id": "confidence", "name": "RICE confidence" } },
              { "number": 2, "field": { "id": "effort", "name": "RICE effort" } },
              { "number": 12, "field": { "id": "score", "name": "RICE score" } }
            ] } } } }
            """);
        for (var updateIndex = 0; updateIndex < 4; updateIndex++)
        {
            handler.EnqueueJson(HttpStatusCode.OK, "{ \"data\": { \"updateProjectV2ItemFieldValue\": { \"projectV2Item\": { \"id\": \"item-id\" } } } }");
        }

        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);
        var projectFieldUpdates = handler.Requests
            .Where(request => request.Body?.Contains("updateProjectV2ItemFieldValue", StringComparison.Ordinal) == true)
            .ToArray();

        // Assert
        result.Messages.ShouldContain("projected owner/repository#997 to GitHub Project 1");
        projectFieldUpdates.Length.ShouldBe(4);
        projectFieldUpdates.ShouldNotContain(request => request.Body?.Contains("\"fieldId\":\"order\"", StringComparison.Ordinal) == true);
        projectFieldUpdates.ShouldNotContain(request => request.Body?.Contains("\"fieldId\":\"reach\"", StringComparison.Ordinal) == true);
        projectFieldUpdates.ShouldNotContain(request => request.Body?.Contains("\"fieldId\":\"impact\"", StringComparison.Ordinal) == true);
        projectFieldUpdates.ShouldNotContain(request => request.Body?.Contains("\"fieldId\":\"confidence\"", StringComparison.Ordinal) == true);
        projectFieldUpdates.ShouldNotContain(request => request.Body?.Contains("\"fieldId\":\"effort\"", StringComparison.Ordinal) == true);
        projectFieldUpdates.ShouldNotContain(request => request.Body?.Contains("\"fieldId\":\"score\"", StringComparison.Ordinal) == true);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("clearProjectV2ItemFieldValue", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_sync_preview_skips_numeric_project_fields_for_untriaged_items()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        repository.Workspace.WriteFile("roadmap/items/RM-002-untriaged.json", RoadmapTestContent.UntriagedIssueJson);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectPreflight(
            handler,
            GitHubProjectSyncTestOperations.CompleteProjectFields("""
                [
                  { "id": "proposed", "name": "proposed" },
                  { "id": "ready", "name": "ready" },
                  { "id": "in-progress", "name": "in_progress" },
                  { "id": "done", "name": "done" },
                  { "id": "dropped", "name": "dropped" }
                ]
                """),
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [] } } } }");
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("preview: set owner/repository#997 Project field Roadmap status to ready", StringComparison.Ordinal);
        run.Output.ShouldNotContain("Roadmap order", StringComparison.Ordinal);
        run.Output.ShouldNotContain("RICE", StringComparison.Ordinal);
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("mutation", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_reports_incompatible_project_field_types_without_mutating_them()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        GitHubProjectSyncTestOperations.EnableProjectTarget(repository.Workspace);
        GitHubProjectSyncTestOperations.MapDefaultItem(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubProjectSyncTestOperations.EnqueueExistingProjectItem(
            handler,
            GitHubProjectSyncTestOperations.ProjectFieldsWithValidStatus("""{ "id": "order", "name": "Roadmap order", "dataType": "TEXT" }"""),
            "{ \"data\": { \"node\": { \"fieldValues\": { \"nodes\": [{ \"optionId\": \"ready\", \"field\": { \"id\": \"status\", \"name\": \"Roadmap status\" } }] } } } }");
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        var result = await syncer.Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain("drift: owner/repository#997 Project field Roadmap order cannot be projected from roadmap source");
        handler.Requests.ShouldNotContain(request => request.Body?.Contains("updateProjectV2ItemFieldValue", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_rejects_held_issue_creation_locks_without_HTTP_requests()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": \"create\" } },\n  \"labels\": [");
        var lockPath = Path.Combine(repository.RootPath, "roadmap/items/RM-001-roadmap-gitops.json.lock");
        await File.WriteAllTextAsync(lockPath, string.Empty, TestContext.Current.CancellationToken);
        using var handler = new TestHttpMessageHandler();
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(RoadmapProject.Load(repository.RootPath), connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(TestContext.Current.CancellationToken);
        var exception = await action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("GitHub issue creation is already in progress for RM-001.", StringComparison.Ordinal);
        exception.Message.ShouldContain(lockPath, StringComparison.Ordinal);
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_aborts_without_HTTP_when_create_intent_changes()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        repository.Replace("roadmap/items/RM-001-roadmap-gitops.json", "\"labels\": [", "\"integrations\": { \"github\": { \"issue\": \"create\" } },\n  \"labels\": [");
        var project = RoadmapProject.Load(repository.RootPath);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json").Replace("\"issue\": \"create\"", "\"issue\": \"do-not-create\"", StringComparison.Ordinal));
        using var handler = new TestHttpMessageHandler();
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(TestContext.Current.CancellationToken);
        var exception = await action.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("GitHub issue mapping changed while synchronizing", StringComparison.Ordinal);
        handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Get_by_label_rejects_unquoted_label_with_spaces()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();

        // Act
        var run = await repository.Run("get", "by-label", "area:", "tooling");

        // Assert
        run.ShouldFail(1, "Unrecognized command or argument 'tooling'.");
        run.Error.ShouldNotContain("repo:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_reports_tool_name_for_config_errors()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();

        // Act
        var run = await repository.Run("get", "next-priority");

        // Assert
        run.ShouldFail(1, "repo: Roadmap config is invalid.");
    }
}
