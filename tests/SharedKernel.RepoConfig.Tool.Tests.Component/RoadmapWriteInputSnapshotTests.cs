namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Tests that the roadmap write-input snapshot digests repository-owned inputs and detects later changes.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class RoadmapWriteInputSnapshotTests
{
    [Fact]
    public async Task Digest_changes_when_a_repository_owned_input_changes()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var first = RoadmapWriteInputSnapshot.Capture(repository.RootPath);
        var config = repository.Workspace.ReadFile("roadmap/config.json");
        repository.Workspace.WriteFile("roadmap/config.json", config + Environment.NewLine);

        // Act
        var second = RoadmapWriteInputSnapshot.Capture(repository.RootPath);

        // Assert
        first.Digest.ShouldMatch("^[0-9a-f]{64}$");
        second.Digest.ShouldMatch("^[0-9a-f]{64}$");
        second.Digest.ShouldNotBe(first.Digest);
    }

    [Fact]
    public async Task Verify_reports_a_deleted_required_file_as_a_stale_plan()
    {
        // Arrange
        using var repository = await RepoConfigScenario.Initialized();
        var snapshot = RoadmapWriteInputSnapshot.Capture(repository.RootPath);
        var deletedPath = Path.Combine(repository.RootPath, "roadmap", "config.json");
        repository.Workspace.DeleteFile("roadmap/config.json");
        Action verify = snapshot.Verify;

        // Act
        var exception = verify.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("changed after the write plan was created", StringComparison.Ordinal);
        exception.Message.ShouldContain(deletedPath, StringComparison.Ordinal);
    }
}
