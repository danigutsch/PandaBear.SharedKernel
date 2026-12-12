namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests that the repository scaffold refuses invalid choices before it writes anything.</summary>
public sealed class RepositoryScaffoldTests
{
    [Fact]
    public async Task An_unknown_language_is_refused_without_writing_the_repository()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var result = await RepositoryScaffold.Run(
            workspace.RootPath, "sample", "main", "cobol", sdkVersion: null, [], force: true, output, error, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(1);
        error.ToString().ShouldStartWith("unknown language 'cobol'; the languages are: ", StringComparison.Ordinal);
        output.ToString().ShouldBeEmpty();
        Directory.EnumerateFileSystemEntries(workspace.RootPath).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_feature_is_refused_without_writing_the_repository_or_reading_policy_sources()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var result = await RepositoryScaffold.Run(
            workspace.RootPath, "sample", "main", "none", sdkVersion: null, ["teleport"], policySources: null, force: true, output, error,
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(1);
        error.ToString().ShouldStartWith("unknown feature 'teleport'; the features are: ", StringComparison.Ordinal);
        output.ToString().ShouldBeEmpty();
        Directory.EnumerateFileSystemEntries(workspace.RootPath).ShouldBeEmpty();
    }
}
