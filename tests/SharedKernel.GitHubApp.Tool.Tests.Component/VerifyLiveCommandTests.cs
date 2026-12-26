using System.Net;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests the <c>verify-live</c> command against a fake GitHub.</summary>
/// <summary>Tests and helpers of the GitHub App library.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
public sealed class VerifyLiveCommandTests
{
    [Fact]
    public async Task Preview_sends_nothing()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("verify-live", "--repo", "o/r");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("proof/github-app-20261223-103005", StringComparison.Ordinal);
        result.Output.ShouldContain("merge the second scratch branch proof/github-app-side-20261223-103005 into it", StringComparison.Ordinal);
        result.Output.ShouldContain("Preview only", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_passing_run_reports_the_facts_narrows_the_token_and_deletes_the_branch()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();

        // Act
        var result = await tool.Run("verify-live", "--repo", "o/r", "--force");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("Verified:", StringComparison.Ordinal);
        result.Output.ShouldContain("branch deleted: proof/github-app-20261223-103005", StringComparison.Ordinal);
        result.Output.ShouldContain("branch deleted: proof/github-app-side-20261223-103005", StringComparison.Ordinal);
        result.Output.ShouldContain("Co-authored-by trailer in the author list: yes (information only)", StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        var mint = tool.GitHub.Calls(HttpMethod.Post, "/app/installations/").ShouldHaveSingleItem();
        mint.Body.ShouldContain("\"repositories\":[\"r\"]", StringComparison.Ordinal);
        tool.GitHub.Calls(HttpMethod.Post, "/repos/o/r/merges").ShouldHaveSingleItem();
        tool.GitHub.Calls(HttpMethod.Delete, "/repos/o/r/git/refs/heads/").Select(static call => call.PathAndQuery).ShouldBe(
            ["/repos/o/r/git/refs/heads/proof/github-app-side-20261223-103005", "/repos/o/r/git/refs/heads/proof/github-app-20261223-103005"]);
    }

    [Fact]
    public async Task An_unverified_commit_exits_nonzero_and_prints_what_differs()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.GitHub.Signed = false;

        // Act
        var result = await tool.Run("verify-live", "--repo", "o/r", "--force");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("differs: commit 1", StringComparison.Ordinal);
        result.Output.ShouldContain("Not verified.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_token_fails_without_touching_the_repository()
    {
        // Arrange
        using var tool = new ToolHarness();
        tool.Install();
        tool.GitHub.TokenStatus = HttpStatusCode.Forbidden;

        // Act
        var result = await tool.Run("verify-live", "--repo", "o/r", "--force");

        // Assert
        result.ExitCode.ShouldBe(77);
        result.Error.ShouldContain("HTTP 403", StringComparison.Ordinal);
        tool.GitHub.Handler.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Keep_leaves_the_branch_and_a_failure_between_the_commits_still_deletes_it()
    {
        // Arrange
        using var kept = new ToolHarness();
        kept.Install();
        using var failing = new ToolHarness();
        failing.Install();
        failing.GitHub.FailCommit = 1;

        // Act
        var keep = await kept.Run("verify-live", "--repo", "o/r", "--force", "--keep");
        var failure = await failing.Run("verify-live", "--repo", "o/r", "--force");

        // Assert
        keep.Output.ShouldContain("branch kept: proof/github-app-20261223-103005", StringComparison.Ordinal);
        keep.Output.ShouldContain("branch kept: proof/github-app-side-20261223-103005", StringComparison.Ordinal);
        kept.GitHub.Calls(HttpMethod.Delete, "/repos/").ShouldBeEmpty();
        failure.ExitCode.ShouldBe(2);
        failing.GitHub.Calls(HttpMethod.Delete, "/repos/o/r/git/refs/heads/").ShouldHaveSingleItem();
    }
}
