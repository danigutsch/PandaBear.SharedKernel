using System.Net;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Tests the <c>rerun-cancelled-run</c> command line against queued GitHub answers, so no test reaches the network.</summary>
[TestScope(TestScope.Component)]
public sealed class RerunCancelledRunTests
{
    private const string Token = "ghs_test-token-value";

    private const string Run =
        """{"id":200,"workflow_id":7,"event":"pull_request","status":"completed","conclusion":"cancelled","head_sha":"abc","head_branch":"feat","head_repository":{"full_name":"octo-org/octo-lib"},"run_attempt":1,"run_started_at":"2026-01-02T03:04:05Z","updated_at":"2026-01-02T03:04:08Z"}""";

    [Fact]
    public async Task A_cancelled_duplicate_is_rerun_with_the_environment_token()
    {
        // Arrange
        var older = Run.Replace("\"id\":200", "\"id\":100", StringComparison.Ordinal);
        using var api = new FakeWorkflowRunsApi(
            (HttpStatusCode.OK, Run),
            (HttpStatusCode.OK, $$"""{"total_count":2,"workflow_runs":[{{Run}},{{older}}]}"""),
            (HttpStatusCode.OK, """[{"number":1,"head":{"sha":"abc"}}]"""),
            (HttpStatusCode.Created, "{}"));

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-cancelled-run", "--repository", "octo-org/octo-lib", "--run", "200"],
            new PrereleasePruningServices(() => api, static name => name == "GH_TOKEN" ? Token : null),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldStartWith("Reran run 200: it is the newest run", StringComparison.Ordinal);
        api.Requests.ShouldAllSatisfy(static request => request.Authorization.ShouldBe("Bearer " + Token));
        api.Requests[^1].Uri.AbsoluteUri.ShouldBe("https://api.github.com/repos/octo-org/octo-lib/actions/runs/200/rerun");
        var printed = result.Output + result.Error;
        printed.ShouldNotContain(Token, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_run_that_is_left_alone_succeeds_and_says_why()
    {
        // Arrange
        using var api = new FakeWorkflowRunsApi((HttpStatusCode.OK, Run.Replace("\"cancelled\"", "\"success\"", StringComparison.Ordinal)));

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-cancelled-run", "--repository", "octo-org/octo-lib", "--run", "200"],
            new PrereleasePruningServices(() => api, static _ => Token),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldSucceed();
        result.Output.ShouldBe("Did not rerun run 200: it is not cancelled.\n");
    }

    [Fact]
    public async Task A_missing_token_sends_no_request()
    {
        // Arrange
        using var api = new FakeWorkflowRunsApi();

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-cancelled-run", "--repository", "octo-org/octo-lib", "--run", "200"],
            new PrereleasePruningServices(() => api, static _ => null),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(2, "Set GH_TOKEN or GITHUB_TOKEN");
        api.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("200/rerun")]
    [InlineData("99999999999999999999")]
    public async Task A_run_ID_that_is_not_a_positive_number_sends_no_request(string run)
    {
        // Arrange
        using var api = new FakeWorkflowRunsApi();

        // Act
        var result = await RepositoryToolInvocation.RunPruning(
            ["rerun-cancelled-run", "--repository", "octo-org/octo-lib", "--run", run],
            new PrereleasePruningServices(() => api, static _ => Token),
            TestContext.Current.CancellationToken);

        // Assert
        result.ShouldFail(1, "--run");
        api.Requests.ShouldBeEmpty();
    }
}
