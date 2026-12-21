using System.Text.Json.Nodes;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests the node identity that GitHub roadmap import records.</summary>
public sealed class GitHubRoadmapNewIdentityTests
{
    [Fact]
    public async Task Initial_import_persists_node_identity_and_repeated_import_is_idempotent()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        GitHubRoadmapReconcileTestOperations.ConfigureEmptySeed(repository.Workspace);
        GitHubRoadmapReconcileIssue[] snapshot =
        [
            GitHubRoadmapSnapshotTestOperations.Issue(100, "New issue", "OPEN") with { NodeId = "I_new" }
        ];
        using var handler = new TestHttpMessageHandler();
        GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        GitHubRoadmapSnapshotTestOperations.Enqueue(handler, snapshot);
        using var client = new HttpClient(handler);

        // Act
        var reconciled = await repository.Run(client, "github", "reconcile", "--force");
        var imported = await repository.Run(client, "github", "import", "--force");
        var repeated = await repository.Run(client, "github", "import");
        var item = JsonNode.Parse(repository.Workspace.ReadFile("roadmap/items/RM-018-github-100.json"));
        var nodeId = item?["integrations"]?["github"]?["nodeId"]?.GetValue<string>();

        // Assert
        reconciled.ShouldSucceedQuietly();
        imported.ShouldSucceedQuietly();
        nodeId.ShouldBe("I_new");
        repeated.ShouldSucceedQuietly();
    }
}
