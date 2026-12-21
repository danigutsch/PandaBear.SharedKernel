using System.Text.Json.Nodes;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests how roadmap import and reconcile treat references to issues in other repositories.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class GitHubRoadmapReferenceTests
{
    [Fact]
    public async Task External_issue_mapping_does_not_request_a_same_number_local_issue_or_remote_write()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        GitHubRoadmapIntakeTestOperations.AddImportedOpenItem(repository.Workspace);
        var content = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json")
            .Replace("\"issue\": 100", "\"issue\": 100, \"repository\": \"other/library\", \"nodeId\": \"I_external\"", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-018-github-100.json", content);
        var project = RoadmapProject.Load(repository.RootPath);
        using var handler = new TestHttpMessageHandler();
        using var client = new HttpClient(handler);
        using var clientConnection = new GitHubConnection(client);

        // Act
        var required = project.GetGitHubIssueNumbers();
        var result = await new GitHubRoadmapSyncer(project, clientConnection).Apply(TestContext.Current.CancellationToken);

        // Assert
        required.ShouldBeEmpty();
        result.Messages.ShouldContain("No roadmap items have GitHub issue mappings or explicit creation requests.");
        repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json").ShouldBe(content);
    }

    [Fact]
    public async Task Same_issue_number_in_different_repositories_is_not_a_duplicate_identity()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        GitHubRoadmapIntakeTestOperations.AddImportedOpenItem(repository.Workspace);
        var content = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json")
            .Replace("RM-018", "RM-019", StringComparison.Ordinal)
            .Replace("\"order\": 11", "\"order\": 12", StringComparison.Ordinal)
            .Replace("\"issue\": 100", "\"issue\": 100, \"repository\": \"other/library\"", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-019-github-100.json", content);
        var order = repository.Workspace.ReadFile("roadmap/order.json").Replace("\"RM-018\"", "\"RM-018\", \"RM-019\"", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/order.json", order);

        // Act
        var issues = RoadmapVerifier.Verify(repository.RootPath);

        // Assert
        issues.ShouldBeEmpty();
    }
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, false, false)]
    public async Task Import_preserves_external_parent_identity_and_reviewed_priority(bool existingChild, bool snapshotHasParent, bool externalParent)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        GitHubRoadmapIntakeTestOperations.AddImportedOpenItem(repository.Workspace);
        var external = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json")
            .Replace("\"issue\": 100", "\"issue\": 18, \"repository\": \"other/library\", \"previousLocations\": [{\"repository\":\"owner/repository\",\"issue\":100}]", StringComparison.Ordinal);
        if (!externalParent)
        {
            external = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json");
        }

        if (existingChild)
        {
            external = external.Replace("\"blocks\": []", "\"blocks\": [\"RM-019\"]", StringComparison.Ordinal);
            var child = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json")
                .Replace("RM-018", "RM-019", StringComparison.Ordinal)
                .Replace("\"order\": 11", "\"order\": 12", StringComparison.Ordinal)
                .Replace("\"issue\": 100", "\"issue\": 101", StringComparison.Ordinal)
                .Replace("\"blockedBy\": []", "\"blockedBy\": [\"RM-018\"]", StringComparison.Ordinal)
                .Replace("\"id\": \"RM-019\"", "\"id\": \"RM-019\", \"parent\": \"RM-018\"", StringComparison.Ordinal);
            repository.Workspace.WriteFile("roadmap/items/RM-019-github-101.json", child);
            repository.Workspace.WriteFile("roadmap/order.json", repository.Workspace.ReadFile("roadmap/order.json").Replace("\"RM-018\"", "\"RM-018\", \"RM-019\"", StringComparison.Ordinal));
        }

        repository.Workspace.WriteFile("roadmap/items/RM-018-github-100.json", external);
        IReadOnlyList<GitHubRoadmapReconcileIssue> snapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(101, "Local child", "OPEN", parent: snapshotHasParent ? GitHubRoadmapSnapshotTestOperations.Relation(18, "OPEN", "other/library") : null)
        ];
        const string manifestPath = "roadmap/reconciliation/open-issues-test.json";
        var manifest = JsonNode.Parse(repository.Workspace.ReadFile(manifestPath))!.AsObject();
        manifest["needsHuman"] = new JsonArray(101);
        manifest["integrity"]!["expectedIssueCount"] = 1;
        manifest["integrity"]!["expectedNeedsHumanCount"] = 1;
        GitHubRoadmapSnapshotTestOperations.Configure(repository.Workspace, manifest.ToJsonString(), snapshot);
        using var handler = new TestHttpMessageHandler();
        if (externalParent)
        {
            GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        }
        else
        {
            handler.Enqueue(GitHubRoadmapSnapshotTestOperations.CreateOpenIssuesResponse(snapshot));
            handler.EnqueueJson(System.Net.HttpStatusCode.OK, """{"data":{"repository":{"issueOrPullRequest":null}},"errors":[{"type":"NOT_FOUND","path":["repository","issueOrPullRequest"]}]}""");
            handler.EnqueueJson(System.Net.HttpStatusCode.NotFound, "{}");
            handler.Enqueue(GitHubRoadmapSnapshotTestOperations.CreateRepositoryCommitResponse());
        }

        using var client = new HttpClient(handler);

        // Act
        var run = await repository.Run(client, "github", "import", "--force");

        // Assert
        run.ShouldSucceedQuietly();
        repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json").ShouldBe(external);
        var imported = JsonNode.Parse(repository.Workspace.ReadFile("roadmap/items/RM-019-github-101.json"))!;
        var parent = imported["parent"]!.GetValue<string>();
        parent.ShouldBe("RM-018");
        if (existingChild)
        {
            var blocker = imported["blockedBy"]![0]!.GetValue<string>();
            blocker.ShouldBe("RM-018");
        }

        RoadmapVerifier.Verify(repository.RootPath).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reconcile_resolves_transfers_without_losing_history_or_mutating_github(bool preview)
    {
        // Arrange
        using var scenario = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(scenario.Workspace);
        GitHubRoadmapIntakeTestOperations.AddImportedOpenItem(scenario.Workspace);
        const string itemPath = "roadmap/items/RM-018-github-100.json";
        var original = scenario.Workspace.ReadFile(itemPath);
        using var handler = new TestHttpMessageHandler();
        GitHubRoadmapReferenceTestOperations.EnqueueTransfer(handler);
        using var client = new HttpClient(handler);
        string[] arguments = preview ? ["github", "reconcile"] : ["github", "reconcile", "--force"];

        // Act
        var run = await scenario.Run(client, arguments);

        // Assert
        run.ShouldSucceedQuietly();
        if (preview)
        {
            scenario.Workspace.ReadFile(itemPath).ShouldBe(original);
        }
        else
        {
            var current = JsonNode.Parse(scenario.Workspace.ReadFile(itemPath))!;
            var github = current["integrations"]!["github"]!;
            var number = github["issue"]!.GetValue<int>();
            number.ShouldBe(18);
            var repository = github["repository"]!.GetValue<string>();
            repository.ShouldBe("other/library");
            var id = current["id"]!.GetValue<string>();
            id.ShouldBe("RM-018");
            var order = current["order"]!.GetValue<int>();
            order.ShouldBe(11);
            var previous = github["previousLocations"]![0]!["issue"]!.GetValue<int>();
            previous.ShouldBe(100);
            RoadmapVerifier.Verify(scenario.RootPath).ShouldBeEmpty();
            var state = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(scenario.Workspace);
            using var repeatHandler = new TestHttpMessageHandler();
            repeatHandler.Enqueue(GitHubRoadmapSnapshotTestOperations.CreateOpenIssuesResponse([]));
            repeatHandler.EnqueueJson(System.Net.HttpStatusCode.OK, """{"data":{"node":{"__typename":"Issue","id":"I_external","number":18,"repository":{"nameWithOwner":"other/library"}}}}""");
            repeatHandler.Enqueue(GitHubRoadmapSnapshotTestOperations.CreateRepositoryCommitResponse());
            using var repeatClient = new HttpClient(repeatHandler);
            var repeatRun = await scenario.Run(repeatClient, arguments);
            repeatRun.ShouldSucceed();
            var repeatedState = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(scenario.Workspace);
            repeatedState.ShouldBe(state);
        }
    }

    [Fact]
    public async Task Reconcile_reports_inaccessible_reference_and_retains_its_reviewed_record()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        GitHubRoadmapIntakeTestOperations.AddImportedOpenItem(repository.Workspace);
        var original = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json");
        using var handler = new TestHttpMessageHandler();
        GitHubRoadmapReferenceTestOperations.EnqueueTransfer(handler, unresolved: true);
        using var client = new HttpClient(handler);

        // Act
        var run = await repository.Run(client, "github", "reconcile", "--force");

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldContain("unresolved: RM-018", StringComparison.Ordinal);
        repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json").ShouldBe(original);
    }

    [Theory]
    [InlineData(System.Net.HttpStatusCode.NotFound, false)]
    [InlineData(System.Net.HttpStatusCode.Gone, false)]
    [InlineData(System.Net.HttpStatusCode.MovedPermanently, false)]
    [InlineData(System.Net.HttpStatusCode.OK, false)]
    [InlineData(System.Net.HttpStatusCode.Gone, true)]
    [InlineData(System.Net.HttpStatusCode.MovedPermanently, true)]
    [InlineData(System.Net.HttpStatusCode.Forbidden, true)]
    public async Task Fresh_sync_skips_unresolved_reference_and_continues_healthy_item(System.Net.HttpStatusCode status, bool preflight)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        GitHubRoadmapIntakeTestOperations.AddImportedOpenItem(repository.Workspace);
        var original = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json");
        var second = original.Replace("RM-018", "RM-019", StringComparison.Ordinal)
            .Replace("\"order\": 11", "\"order\": 12", StringComparison.Ordinal)
            .Replace("\"issue\": 100", "\"issue\": 101", StringComparison.Ordinal)
            .Replace("\"labels\": []", "\"labels\": [\"area: tooling\"]", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-019-github-101.json", second);
        repository.Workspace.WriteFile("roadmap/order.json", repository.Workspace.ReadFile("roadmap/order.json").Replace("\"RM-018\"", "\"RM-018\", \"RM-019\"", StringComparison.Ordinal));
        using var handler = new TestHttpMessageHandler();
        if (!preflight)
        {
            handler.EnqueueJson(System.Net.HttpStatusCode.NotFound, "{}");
        }

        handler.EnqueueJson(status, "{}");
        handler.EnqueueJson(System.Net.HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(System.Net.HttpStatusCode.OK, """{"number":101,"node_id":"I_healthy","html_url":"https://github.com/owner/repository/issues/101","labels":[]}""");
        handler.EnqueueJson(System.Net.HttpStatusCode.OK, "{}");
        using var client = new HttpClient(handler);
        using var clientConnection = new GitHubConnection(client);
        var project = RoadmapProject.Load(repository.RootPath);
        var state = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(repository.Workspace);

        // Act
        var result = await new GitHubRoadmapSyncer(project, clientConnection).Apply(TestContext.Current.CancellationToken);

        // Assert
        result.Messages.ShouldContain(message => message.Contains("unresolved: RM-018", StringComparison.Ordinal));
        result.Messages.ShouldContain("updated labels for owner/repository#101 from RM-019");
        handler.Requests.ShouldNotContain(request => request.Method == HttpMethod.Post && request.PathAndQuery.Contains("/100/", StringComparison.Ordinal));
        var after = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(repository.Workspace);
        after.ShouldBe(state);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fresh_sync_verifies_changed_node_ID_without_rejecting_valid_format_migration(bool transferred)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        GitHubRoadmapIntakeTestOperations.AddImportedOpenItem(repository.Workspace);
        var original = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json")
            .Replace("\"issue\": 100", "\"issue\": 100, \"nodeId\": \"I_current\"", StringComparison.Ordinal)
            .Replace("\"labels\": []", "\"labels\": [\"area: tooling\"]", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-018-github-100.json", original);
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(System.Net.HttpStatusCode.NotFound, "{}");
        handler.EnqueueJson(System.Net.HttpStatusCode.OK, """{"number":100,"node_id":"I_legacy","html_url":"https://github.com/owner/repository/issues/100","labels":[]}""");
        handler.EnqueueJson(System.Net.HttpStatusCode.OK, transferred
            ? """{"data":{"node":{"__typename":"Issue","id":"I_current","number":18,"repository":{"nameWithOwner":"other/library"}}}}"""
            : """{"data":{"node":{"__typename":"Issue","id":"I_current","number":100,"repository":{"nameWithOwner":"owner/repository"}}}}""");
        if (!transferred)
        {
            handler.EnqueueJson(System.Net.HttpStatusCode.OK, "{}");
        }

        using var client = new HttpClient(handler);
        using var clientConnection = new GitHubConnection(client);
        var project = RoadmapProject.Load(repository.RootPath);

        // Act
        var result = await new GitHubRoadmapSyncer(project, clientConnection).Apply(TestContext.Current.CancellationToken);

        // Assert
        if (transferred)
        {
            result.Messages.ShouldContain(message => message.Contains("unresolved: RM-018", StringComparison.Ordinal));
            handler.Requests.ShouldNotContain(request => request.PathAndQuery.Contains("/labels", StringComparison.Ordinal));
        }
        else
        {
            result.Messages.ShouldContain("updated labels for owner/repository#100 from RM-018");
            handler.Requests.ShouldContain(request => request.Method == HttpMethod.Post && request.PathAndQuery.EndsWith("/labels", StringComparison.Ordinal));
        }

        repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json").ShouldBe(original);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Import_requires_exact_external_blocker_mapping_and_preserves_inverse_links(bool mapped)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        GitHubRoadmapIntakeTestOperations.AddImportedOpenItem(repository.Workspace);
        var external = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json")
            .Replace("\"issue\": 100", mapped ? "\"issue\": 18, \"repository\": \"other/library\"" : "\"issue\": 19, \"repository\": \"other/library\"", StringComparison.Ordinal);
        repository.Workspace.WriteFile("roadmap/items/RM-018-github-100.json", external);
        IReadOnlyList<GitHubRoadmapReconcileIssue> snapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(101, "Blocked local work", "OPEN", blockedBy: [GitHubRoadmapSnapshotTestOperations.Relation(18, "OPEN", "other/library")])
        ];
        const string manifestPath = "roadmap/reconciliation/open-issues-test.json";
        var manifest = JsonNode.Parse(repository.Workspace.ReadFile(manifestPath))!.AsObject();
        manifest["needsHuman"] = new JsonArray(101);
        manifest["integrity"]!["expectedIssueCount"] = 1;
        manifest["integrity"]!["expectedNeedsHumanCount"] = 1;
        manifest["integrity"]!["expectedExternalBlockerEdgeCount"] = 1;
        manifest["externalBlockerEdges"] = JsonNode.Parse("""[{"blocker":{"repository":"other/library","issue":18,"state":"OPEN"},"blocked":{"repository":"owner/repository","issue":101,"state":"OPEN"}}]""");
        GitHubRoadmapSnapshotTestOperations.Configure(repository.Workspace, manifest.ToJsonString(), snapshot);
        var state = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        using var client = new HttpClient(handler);

        // Act
        var run = await repository.Run(client, "github", "import", "--force");

        // Assert
        if (!mapped)
        {
            run.ShouldFail(1, "other/library#18 requires an accessible exact roadmap mapping");
            var after = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(repository.Workspace);
            after.ShouldBe(state);
        }
        else
        {
            run.ShouldSucceedQuietly();
            var local = JsonNode.Parse(repository.Workspace.ReadFile("roadmap/items/RM-019-github-101.json"))!;
            var blocker = local["blockedBy"]![0]!.GetValue<string>();
            blocker.ShouldBe("RM-018");
            var impact = local["scoring"]!["impact"]!.GetValue<decimal>();
            impact.ShouldBe(2);
            var remote = JsonNode.Parse(repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json"))!;
            var blocked = remote["blocks"]![0]!.GetValue<string>();
            blocked.ShouldBe("RM-019");
            var order = remote["order"]!.GetValue<int>();
            order.ShouldBe(11);
            RoadmapVerifier.Verify(repository.RootPath).ShouldBeEmpty();
        }
    }

    [Theory]
    [InlineData("blocker")]
    [InlineData("parent")]
    [InlineData("closed")]
    public async Task Import_rejects_invalid_graph_through_preserved_external_record_before_writing(string scenario)
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        GitHubRoadmapIntakeTestOperations.AddImportedOpenItem(repository.Workspace);
        var template = repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json");
        var external = JsonNode.Parse(template)!;
        external["integrations"]!["github"]!["issue"] = 18;
        external["integrations"]!["github"]!["repository"] = "other/library";
        var local = JsonNode.Parse(template)!;
        local["id"] = "RM-019";
        local["order"] = 12;
        local["integrations"]!["github"]!["issue"] = 101;
        if (scenario == "blocker")
        {
            external["blocks"] = new JsonArray("RM-019");
            local["blockedBy"] = new JsonArray("RM-018");
        }
        else if (scenario == "parent")
        {
            external["parent"] = "RM-019";
        }
        else
        {
            external["status"] = "done";
            external["triage"] = "untriaged";
            external.AsObject().Remove("order");
            external.AsObject().Remove("scoring");
        }

        repository.Workspace.WriteFile("roadmap/items/RM-018-github-100.json", external.ToJsonString());
        repository.Workspace.WriteFile("roadmap/items/RM-019-github-101.json", local.ToJsonString());
        repository.Workspace.WriteFile("roadmap/order.json", scenario == "closed"
            ? """{"items":["RM-001","RM-019"]}"""
            : """{"items":["RM-001","RM-018","RM-019"]}""");
        var remote = GitHubRoadmapSnapshotTestOperations.Relation(18, "OPEN", "other/library");
        IReadOnlyList<GitHubRoadmapReconcileIssue> snapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(101, "Local work", "OPEN",
                parent: scenario == "parent" ? remote : null,
                blocking: scenario == "blocker" ? [remote] : [],
                blockedBy: scenario == "closed" ? [remote] : [])
        ];
        var manifest = JsonNode.Parse(repository.Workspace.ReadFile("roadmap/reconciliation/open-issues-test.json"))!.AsObject();
        manifest["needsHuman"] = new JsonArray(101);
        manifest["integrity"]!["expectedIssueCount"] = 1;
        manifest["integrity"]!["expectedNeedsHumanCount"] = 1;
        if (scenario != "parent")
        {
            manifest["integrity"]!["expectedExternalBlockerEdgeCount"] = 1;
            manifest["externalBlockerEdges"] = JsonNode.Parse(scenario == "blocker"
                ? """[{"blocker":{"repository":"owner/repository","issue":101,"state":"OPEN"},"blocked":{"repository":"other/library","issue":18,"state":"OPEN"}}]"""
                : """[{"blocker":{"repository":"other/library","issue":18,"state":"OPEN"},"blocked":{"repository":"owner/repository","issue":101,"state":"OPEN"}}]""");
        }

        GitHubRoadmapSnapshotTestOperations.Configure(repository.Workspace, manifest.ToJsonString(), snapshot);
        var state = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(repository.Workspace);
        using var handler = new TestHttpMessageHandler();
        GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        using var client = new HttpClient(handler);

        // Act
        var run = await repository.Run(client, "github", "import", "--force");

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain(scenario == "closed" ? "closed roadmap item" : "cycle", StringComparison.OrdinalIgnoreCase);
        var after = GitHubRoadmapIntakeTestOperations.ReadRoadmapState(repository.Workspace);
        after.ShouldBe(state);
    }
}
