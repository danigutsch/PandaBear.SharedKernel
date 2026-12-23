namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class BranchTargetTests
{
    [Theory]
    [InlineData("o/r", "feature/x-1.2_3")]
    [InlineData("my-org/my.repo_1", "main")]
    public void Valid_names_are_accepted(string repository, string branch)
    {
        // Act
        var target = BranchTarget.Create(repository, branch);

        // Assert
        target.Repository.ShouldBe(repository);
        target.Branch.ShouldBe(branch);
    }

    [Theory]
    [InlineData("o", "b")]
    [InlineData("o/r/x", "b")]
    [InlineData("o/..", "b")]
    [InlineData("o/", "b")]
    [InlineData("o/r?x", "b")]
    [InlineData("o/r", "")]
    [InlineData("o/r", "-x")]
    [InlineData("o/r", ".x")]
    [InlineData("o/r", "/x")]
    [InlineData("o/r", "x/")]
    [InlineData("o/r", "x.")]
    [InlineData("o/r", "a..b")]
    [InlineData("o/r", "a//b")]
    [InlineData("o/r", "a/.b")]
    [InlineData("o/r", "a.lock")]
    [InlineData("o/r", "a b")]
    [InlineData("o/r", "a?b")]
    public void Invalid_names_are_refused(string repository, string branch)
    {
        // Act
        var act = () => BranchTarget.Create(repository, branch);

        // Assert
        act.ShouldThrow<GitHubAppException>();
    }
}
