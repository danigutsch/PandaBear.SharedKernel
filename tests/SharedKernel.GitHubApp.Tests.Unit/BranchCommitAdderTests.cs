using System.Runtime.Versioning;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests that <see cref="BranchCommitAdder"/> passes only full commit ids of a caller to <c>git</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class BranchCommitAdderTests
{
    [Theory]
    [InlineData("HEAD")]
    [InlineData("--help")]
    [InlineData("abc123")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public async Task A_commit_that_is_not_a_full_ID_is_refused_before_git_runs(string id)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var (repository, _) = await GitHistory.WithBase(ct);
        using var disposable = repository;
        var adder = new BranchCommitAdder(repository.RootPath);

        Func<Task> addAct = async () => await adder.Add("origin", "feature/a", [new LocalCommit(id, "x", ["x"])], ct);
        Func<Task> readAct = async () => await adder.ReadSignature(id, ct);

        // Act
        var add = await addAct.ShouldThrow<GitHubAppException>();
        var read = await readAct.ShouldThrow<GitHubAppException>();

        // Assert
        add.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
        read.Failure.ShouldBe(GitHubAppFailure.InvalidInput);
    }
}
