using System.Net;
using System.Runtime.Versioning;
using System.Text.Json;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Tests the <c>merge</c> command against temporary Git repositories and a fake GitHub.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHubApp")]
[UnsupportedOSPlatform("windows")]
public sealed class MergeCommandTests
{
    [Fact]
    public async Task Preview_names_both_tips_and_sends_nothing()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();

        // Act
        var result = await scenario.Merge();

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain($"merge feature/lower at {scenario.LowerTip[..12]} into feature/upper at {scenario.UpperTip[..12]}, tree ", StringComparison.Ordinal);
        result.Output.ShouldContain("Preview only", StringComparison.Ordinal);
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Force_merges_the_commit_that_was_read_and_reports_a_verified_merge_commit()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();
        await scenario.AnswerTheLocalTree();

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain($"merged as {FakeGitHub.MergeOid}, verified, tree {scenario.Tool.GitHub.MergeTree}", StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        result.Error.ShouldBeEmpty();
        var call = scenario.Tool.GitHub.Calls(HttpMethod.Post, "/repos/o/r/merges").ShouldHaveSingleItem();
        call.Message.Headers.Authorization!.Parameter.ShouldBe(FakeGitHub.Secret);
        using var sent = JsonDocument.Parse(call.Body!);
        sent.RootElement.GetProperty("base").GetString().ShouldBe("feature/upper");
        sent.RootElement.GetProperty("head").GetString().ShouldBe(scenario.LowerTip);
        scenario.Tool.GitHub.Handler.Requests.ShouldNotContain(static request => request.Method == HttpMethod.Patch || request.Method == HttpMethod.Delete || request.Method == HttpMethod.Put);
    }

    [Fact]
    public async Task A_preview_of_a_branch_that_already_holds_the_other_one_sends_nothing()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();
        await scenario.Fetched("feature/upper", scenario.LowerTip);

        // Act
        var result = await scenario.Merge();

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("Nothing to merge: feature/upper", StringComparison.Ordinal);
        result.Output.ShouldContain("judged from the fetched branches", StringComparison.Ordinal);
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Force_confirms_both_remote_tips_before_it_reports_nothing_to_merge()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();
        await scenario.Fetched("feature/upper", scenario.LowerTip);
        scenario.Tool.GitHub.Heads["feature/upper"] = scenario.LowerTip;

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("Nothing to merge: feature/upper", StringComparison.Ordinal);
        result.Output.ShouldNotContain("judged from the fetched branches", StringComparison.Ordinal);
        scenario.Tool.GitHub.Calls(HttpMethod.Get, "/repos/o/r/git/ref/heads/feature/").Count.ShouldBe(2);
        scenario.Tool.GitHub.Calls(HttpMethod.Post, "/repos/o/r/merges").ShouldBeEmpty();
    }

    [Fact]
    public async Task Force_refuses_to_report_nothing_to_merge_from_a_stale_fetch()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();
        await scenario.Fetched("feature/upper", scenario.LowerTip);
        scenario.Tool.GitHub.Heads["feature/upper"] = scenario.LowerTip;
        scenario.Tool.GitHub.Heads["feature/lower"] = FakeGitHub.BaseOid;

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain($"The remote branch feature/lower is not at {scenario.LowerTip}", StringComparison.Ordinal);
        result.Output.ShouldNotContain("Nothing to merge", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_conflict_is_refused_before_any_request()
    {
        // Arrange
        using var scenario = await MergeScenario.Create(lowerFile: "u.txt");

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("has a conflict, and this command resolves none.", StringComparison.Ordinal);
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_remote_branch_that_moved_since_the_fetch_is_refused_without_a_merge()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();
        scenario.Tool.GitHub.Heads["feature/upper"] = FakeGitHub.BaseOid;

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain($"The remote branch feature/upper is not at {scenario.UpperTip}", StringComparison.Ordinal);
        result.Error.ShouldContain("Fetch and run the command again.", StringComparison.Ordinal);
        scenario.Tool.GitHub.Calls(HttpMethod.Post, "/repos/o/r/merges").ShouldBeEmpty();
    }

    [Fact]
    public async Task A_merge_commit_with_another_tree_than_the_local_merge_is_a_failure()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain($"The merge commit {FakeGitHub.MergeOid} is on the branch with the tree {scenario.Tool.GitHub.MergeTree}, which is not the tree ", StringComparison.Ordinal);
        result.Output.ShouldNotContain("merged as", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unverified_merge_commit_is_a_failure()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();
        await scenario.AnswerTheLocalTree();
        scenario.Tool.GitHub.MergeVerified = false;

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("GitHub does not report it as verified.", StringComparison.Ordinal);
        result.Output.ShouldNotContain("merged as", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Nothing_to_merge_on_the_remote_after_a_local_merge_is_a_failure()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();
        scenario.Tool.GitHub.MergeStatus = HttpStatusCode.NoContent;

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("GitHub reports nothing to merge, so the branch feature/upper moved after it was read. Fetch and run the command again.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_conflict_that_only_the_remote_finds_is_a_failure_that_never_repeats_the_answer()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();
        scenario.Tool.GitHub.MergeStatus = HttpStatusCode.Conflict;

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("GitHub cannot merge feature/lower into feature/upper without a conflict", StringComparison.Ordinal);
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_token_names_the_token_file_and_never_the_token()
    {
        // Arrange
        using var scenario = await MergeScenario.Create();
        scenario.Tool.GitHub.Refusal = HttpStatusCode.Forbidden;

        // Act
        var result = await scenario.Merge("--force");

        // Assert
        result.ExitCode.ShouldBe(77);
        result.Error.ShouldContain(scenario.TokenFile, StringComparison.Ordinal);
        result.Error.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
        result.Output.ShouldNotContain(FakeGitHub.Secret, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("feature/missing", "origin", 2)]
    [InlineData("../lower", "origin", 78)]
    [InlineData("feature/lower", "../origin", 78)]
    [InlineData("feature/lower", "upstream", 2)]
    public async Task A_branch_or_remote_that_cannot_be_read_sends_nothing(string from, string remote, int exitCode)
    {
        // Arrange
        using var scenario = await MergeScenario.Create();

        // Act
        var result = await scenario.MergeFrom(from, "--remote", remote, "--force");

        // Assert
        result.ExitCode.ShouldBe(exitCode);
        scenario.Tool.GitHub.Handler.Requests.ShouldBeEmpty();
    }
}
