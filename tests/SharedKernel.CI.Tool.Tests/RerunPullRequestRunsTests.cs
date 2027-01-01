using System.Net;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Tests the <c>rerun-pull-request-runs</c> command line against queued GitHub answers, so no test reaches the network.</summary>
[TestScope(TestScope.Component)]
public sealed class RerunPullRequestRunsTests
{
    private const string Token = "ghs_test-token-value";

    private const string Sha = "0123456789abcdef0123456789abcdef01234567";

    private const string Runs =
        """
        {"total_count":2,"workflow_runs":[
        {"id":200,"name":"Validation","workflow_id":8,"event":"pull_request","status":"in_progress","conclusion":null,"head_sha":"0123456789abcdef0123456789abcdef01234567","head_branch":"feat","head_repository":{"full_name":"octo-org/octo-lib"},"run_attempt":1,"run_started_at":"2026-01-02T03:04:05Z","updated_at":"2026-01-02T03:04:08Z"},
        {"id":100,"name":"PR Metadata","workflow_id":7,"event":"pull_request","status":"completed","conclusion":"success","head_sha":"0123456789abcdef0123456789abcdef01234567","head_branch":"feat","head_repository":{"full_name":"octo-org/octo-lib"},"run_attempt":1,"run_started_at":"2026-01-02T03:04:05Z","updated_at":"2026-01-02T03:04:08Z"}]}
        """;

    [Fact]
    public async Task The_run_of_each_workflow_is_rerun_with_the_environment_token_unless_it_is_in_progress()
    {
        // Arrange
        using var api = new FakeWorkflowRunsApi((HttpStatusCode.OK, Runs), (HttpStatusCode.Created, "{}"));

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-pull-request-runs", "--repository", "octo-org/octo-lib", "--sha", Sha, "--workflow", "PR Metadata", "--workflow", "Validation"],
            new PrereleasePruningServices(() => api, static name => name == "GH_TOKEN" ? Token : null),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe("Reran run 100 of PR Metadata.\nDid not rerun run 200 of Validation: it is still in progress.\n");
        api.Requests.ShouldAllSatisfy(static request => request.Authorization.ShouldBe("Bearer " + Token));
        api.Requests.Select(static request => request.Method + " " + request.Uri.AbsoluteUri).ShouldBe(
            [
                "GET https://api.github.com/repos/octo-org/octo-lib/actions/runs?event=pull_request&head_sha=" + Sha + "&per_page=100",
                "POST https://api.github.com/repos/octo-org/octo-lib/actions/runs/100/rerun",
            ]);
        var printed = result.Output + result.Error;
        printed.ShouldNotContain(Token, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_workflow_without_a_run_fails_after_the_others_are_rerun()
    {
        // Arrange
        using var api = new FakeWorkflowRunsApi((HttpStatusCode.OK, Runs), (HttpStatusCode.Created, "{}"));

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-pull-request-runs", "--repository", "octo-org/octo-lib", "--sha", Sha, "--workflow", "Docs", "--workflow", "PR Metadata", "--workflow", "Lint"],
            new PrereleasePruningServices(() => api, static _ => Token),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(
            2,
            "No pull_request run of the workflows Docs, Lint exists for commit " + Sha + ". Close and reopen the pull request to start them.");
        result.Output.ShouldBe("Reran run 100 of PR Metadata.\n");
        api.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_missing_token_sends_no_request()
    {
        // Arrange
        using var api = new FakeWorkflowRunsApi();

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-pull-request-runs", "--repository", "octo-org/octo-lib", "--sha", Sha, "--workflow", "PR Metadata"],
            new PrereleasePruningServices(() => api, static _ => null),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, "Set GH_TOKEN or GITHUB_TOKEN");
        api.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("main")]
    [InlineData("0123456789abcdef0123456789abcdef0123456")]
    [InlineData("0123456789ABCDEF0123456789abcdef01234567")]
    [InlineData("0123456789abcdef0123456789abcdef01234567&per_page=1")]
    public async Task A_commit_that_is_not_a_full_object_ID_sends_no_request(string sha)
    {
        // Arrange
        using var api = new FakeWorkflowRunsApi();

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-pull-request-runs", "--repository", "octo-org/octo-lib", "--sha", sha, "--workflow", "PR Metadata"],
            new PrereleasePruningServices(() => api, static _ => Token),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(1, "--sha requires a full commit ID");
        api.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public async Task A_workflow_name_that_is_empty_sends_no_request(string workflow)
    {
        // Arrange
        using var api = new FakeWorkflowRunsApi();

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-pull-request-runs", "--repository", "octo-org/octo-lib", "--sha", Sha, "--workflow", workflow],
            new PrereleasePruningServices(() => api, static _ => Token),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(1, "--workflow requires the name of a workflow.");
        api.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_command_that_names_no_workflow_sends_no_request()
    {
        // Arrange
        using var api = new FakeWorkflowRunsApi();

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-pull-request-runs", "--repository", "octo-org/octo-lib", "--sha", Sha],
            new PrereleasePruningServices(() => api, static _ => Token),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, "Name at least one workflow with --workflow; no request was sent.");
        api.Requests.ShouldBeEmpty();
    }
}
