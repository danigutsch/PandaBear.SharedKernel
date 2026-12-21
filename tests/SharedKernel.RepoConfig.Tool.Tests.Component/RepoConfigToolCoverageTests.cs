namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the repo config command line for argument errors, init, diff, set, get, GitHub sync failures, and verify output.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class RepoConfigToolCoverageTests
{
    [Fact]
    public async Task Unknown_command_is_a_parse_error()
    {
        // Arrange
        using var directory = CommandLineScenario.InEmptyDirectory();

        // Act
        var run = await directory.Run("unknown");

        // Assert
        run.ShouldFail(1, "Unrecognized command or argument 'unknown'.");
    }

    [Fact]
    public async Task Init_reports_when_structure_already_exists()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();

        // Act
        var run = await repository.Run("init");

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("Repository roadmap structure is already initialized.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Diff_reports_valid_and_invalid_structure()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();

        // Act
        var validRun = await repository.Run("diff");
        repository.Workspace.DeleteFile("roadmap/config.json");
        var invalidRun = await repository.Run("diff");

        // Assert
        validRun.ShouldSucceed();
        validRun.Output.ShouldContain("Repository config has no drift.", StringComparison.Ordinal);
        invalidRun.ShouldFail(1, "Repository config drift:");
    }

    [Fact]
    public async Task Set_rejects_missing_extra_and_unsupported_arguments_without_writing()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var configBefore = repository.Workspace.ReadFile("roadmap/config.json");

        // Act
        var missingRun = await repository.Run("set");
        var extraRun = await repository.Run("set", "github.repository", "owner/repo", "extra");
        var unsupportedRun = await repository.Run("set", "unknown", "value");
        var configAfter = repository.Workspace.ReadFile("roadmap/config.json");

        // Assert
        missingRun.ShouldFail(1, "Required argument 'key' missing for command: 'set'.");
        extraRun.ShouldFail(1, "Unrecognized command or argument 'extra'.");
        unsupportedRun.ShouldFail(1, "Argument 'unknown' not recognized.");
        unsupportedRun.Error.ShouldContain("'github.repository'", StringComparison.Ordinal);
        configAfter.ShouldBe(configBefore);
    }

    [Fact]
    public async Task Get_project_queries_cover_priority_taxonomy_and_blocker_views()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var epicText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", epicText.Replace("\"blocks\": []", "\"blocks\": [\"RM-002\"]", StringComparison.Ordinal));
        repository.Workspace.WriteFile("roadmap/items/RM-002-follow-up.json", RoadmapTestContent.BlockedIssueJson);
        repository.Workspace.WriteFile("roadmap/items/RM-003-enabler.json", RoadmapTestContent.UnblockedEnablerJson);
        repository.Workspace.WriteFile("roadmap/order.json", "{ \"items\": [\"RM-001\", \"RM-002\", \"RM-003\"] }");

        // Act
        var nextPriorityRun = await repository.Run("get", "next-priority", "--limit", "2");
        var nextBlockersRun = await repository.Run("get", "next-blockers");
        var nextEnablersRun = await repository.Run("get", "next-enablers");
        var lowHangingFruitRun = await repository.Run("get", "low-hanging-fruit");
        var paretoRun = await repository.Run("get", "pareto", "--limit", "1");
        var blockingOverviewRun = await repository.Run("get", "blocking-overview");
        var tagsRun = await repository.Run("get", "tags");
        var labelsRun = await repository.Run("get", "labels");
        var byTagRun = await repository.Run("get", "by-tag", "enabler");
        var byLabelRun = await repository.Run("get", "by-label", "area: tooling");
        var nextIssueRun = await repository.Run("get", "next-unblocked", "--type", "issue");
        var outputText = string.Concat(nextPriorityRun.Output, nextBlockersRun.Output, nextEnablersRun.Output, lowHangingFruitRun.Output, paretoRun.Output, blockingOverviewRun.Output, tagsRun.Output, labelsRun.Output, byTagRun.Output, byLabelRun.Output);
        var nextIssueOutputText = nextIssueRun.Output;

        // Assert
        nextPriorityRun.ShouldSucceed();
        nextBlockersRun.ShouldSucceed();
        nextEnablersRun.ShouldSucceed();
        lowHangingFruitRun.ShouldSucceed();
        paretoRun.ShouldSucceed();
        blockingOverviewRun.ShouldSucceed();
        tagsRun.ShouldSucceed();
        labelsRun.ShouldSucceed();
        byTagRun.ShouldSucceed();
        byLabelRun.ShouldSucceed();
        nextIssueRun.ShouldSucceed();
        outputText.ShouldContain("RM-001 | epic", StringComparison.Ordinal);
        outputText.ShouldContain("RM-003 | enabler", StringComparison.Ordinal);
        outputText.ShouldContain("RM-002 blocked by RM-001", StringComparison.Ordinal);
        outputText.ShouldContain("enabler | 1", StringComparison.Ordinal);
        outputText.ShouldContain("area: tooling | 3", StringComparison.Ordinal);
        nextIssueOutputText.ShouldContain("No matching roadmap items.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Get_rejects_invalid_options_before_loading_config()
    {
        // Arrange
        using var repository = RepoConfigScenario.Uninitialized();
        using var commandLine = CommandLineScenario.In(repository.RootPath);

        // Act
        var missingTypeRun = await commandLine.Run("get", "next-priority", "--root", repository.RootPath, "--type");
        var invalidLimitRun = await repository.Run("get", "next-priority", "--limit", "none");
        var zeroLimitRun = await repository.Run("get", "next-priority", "--limit", "0");
        var unknownOptionRun = await repository.Run("get", "next-priority", "--unknown");
        var errorText = string.Concat(missingTypeRun.Error, invalidLimitRun.Error, zeroLimitRun.Error, unknownOptionRun.Error);

        // Assert
        missingTypeRun.ExitCode.ShouldBe(1);
        invalidLimitRun.ExitCode.ShouldBe(1);
        zeroLimitRun.ExitCode.ShouldBe(1);
        unknownOptionRun.ExitCode.ShouldBe(1);
        errorText.ShouldContain("Required argument missing for option: '--type'.", StringComparison.Ordinal);
        errorText.ShouldContain("--limit must be a positive whole number: none", StringComparison.Ordinal);
        errorText.ShouldContain("--limit must be a positive whole number: 0", StringComparison.Ordinal);
        errorText.ShouldContain("get next-priority does not take a value; found '--unknown'.", StringComparison.Ordinal);
        errorText.ShouldNotContain("repo:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_sync_rejects_invalid_arguments_and_previews_empty_mappings()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);

        // Act
        var missingCommandRun = await repository.Run("github");
        var unknownOptionRun = await repository.Run("github", "sync", "--unknown");
        var emptyMappingsRun = await repository.Run("github", "sync");

        // Assert
        missingCommandRun.ShouldFail(1, "Required command was not provided.");
        unknownOptionRun.ShouldFail(1, "Unrecognized command or argument '--unknown'.");
        emptyMappingsRun.ShouldSucceedQuietly();
        emptyMappingsRun.Output.ShouldContain("No roadmap items have GitHub issue mappings or explicit creation requests.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_roadmap_syncer_apply_propagates_HTTP_request_errors_for_application_boundary()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        var itemText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", itemText.Replace("\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [", StringComparison.Ordinal));
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = TestHttpMessageHandler.FromException(new HttpRequestException("network unavailable"));
        using var httpClient = new HttpClient(handler);
        using var connection = new GitHubConnection(httpClient);
        var syncer = new GitHubRoadmapSyncer(project, connection);

        // Act
        Func<Task> action = async () => await syncer.Apply(TestContext.Current.CancellationToken);
        var exception = await action.ShouldThrow<HttpRequestException>();

        // Assert
        exception.Message.ShouldContain("network unavailable", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_sync_force_reports_safe_diagnostic_for_HTTP_request_errors()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        var itemText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", itemText.Replace("\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [", StringComparison.Ordinal));
        using var handler = TestHttpMessageHandler.FromException(new HttpRequestException("ghp_transport_token"));
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync", "--force");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe("repo: GitHub sync request failed.\n");
        run.Error.ShouldNotContain("ghp_transport_token", StringComparison.Ordinal);
    }

    [Fact]
    public async Task GitHub_sync_force_reports_safe_diagnostic_for_timeouts()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        RoadmapConfigTestOperations.EnableGitHubSync(repository.Workspace);
        var itemText = repository.Workspace.ReadFile("roadmap/items/RM-001-roadmap-gitops.json");
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", itemText.Replace("\"labels\": [", "\"integrations\": { \"github\": { \"issue\": 997 } },\n  \"labels\": [", StringComparison.Ordinal));
        using var handler = TestHttpMessageHandler.FromException(new TimeoutException("GitHub sync timed out after 30 seconds."));
        using var httpClient = new HttpClient(handler);

        // Act
        var run = await repository.Run(httpClient, "github", "sync", "--force");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe("repo: GitHub sync timed out after 30 seconds.\n");
    }

    [Fact]
    public async Task Verify_reports_config_and_item_policy_violations()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        repository.Workspace.WriteFile("roadmap/config.json", RoadmapTestContent.InvalidConfigJson);
        repository.Workspace.WriteFile("roadmap/items/RM-001-roadmap-gitops.json", RoadmapTestContent.InvalidItemJson);

        // Act
        var run = await repository.Run("verify");

        // Assert
        run.ShouldFail(1, "id must start with RM-.");
        run.Error.ShouldContainInOrder(
            "sourceOfTruth must be repository.",
            "allowed.statuses must contain at least one status.",
            "project.ordering must be order.",
            "integrations.github.enabled must be a Boolean.",
            "scoring.model must be RICE.");
        run.Error.ShouldContain("Unknown roadmap type: mystery.", StringComparison.Ordinal);
        run.Error.ShouldContain("order must be 1 or greater.", StringComparison.Ordinal);
        run.Error.ShouldContain("blockedBy must be an array.", StringComparison.Ordinal);
    }
}
