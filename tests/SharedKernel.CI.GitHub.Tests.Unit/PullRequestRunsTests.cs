using System.Net;

namespace SharedKernel.CI.GitHub.Tests.Unit;

/// <summary>Guards which runs a rerun of the pull request runs of a commit restarts: the newest completed run of each named workflow.</summary>
public sealed class PullRequestRunsTests
{
    [Fact]
    public async Task The_run_of_each_named_workflow_is_rerun_after_one_list_request()
    {
        // Arrange
        using var scenario = new PullRequestRunsScenario();

        // Act
        var outcomes = await scenario.Rerun("PR Metadata", "Validation");

        // Assert
        outcomes.ShouldBe([new("PR Metadata", 100, true), new("Validation", 200, true)]);
        scenario.Requests.ShouldBe(
            ["GET " + PullRequestRunsScenario.ListRequest, PullRequestRunsScenario.RerunRequest(100), PullRequestRunsScenario.RerunRequest(200)]);
    }

    [Fact]
    public async Task Only_the_newest_run_of_a_workflow_is_rerun()
    {
        // Arrange
        using var scenario = new PullRequestRunsScenario();
        scenario.Runs.Insert(0, PullRequestRunsScenario.CreateRun(300, "PR Metadata"));
        scenario.Runs.Add(PullRequestRunsScenario.CreateRun(50, "PR Metadata"));

        // Act
        var outcomes = await scenario.Rerun("PR Metadata");

        // Assert
        outcomes.ShouldBe([new("PR Metadata", 300, true)]);
        scenario.Requests.Last().ShouldBe(PullRequestRunsScenario.RerunRequest(300));
    }

    [Fact]
    public async Task A_workflow_that_is_not_named_keeps_its_run()
    {
        // Arrange
        using var scenario = new PullRequestRunsScenario();
        scenario.Runs.Add(PullRequestRunsScenario.CreateRun(300, null));

        // Act
        var outcomes = await scenario.Rerun("Validation");

        // Assert
        outcomes.ShouldBe([new("Validation", 200, true)]);
        scenario.Requests.Count().ShouldBe(2, "Run 100 and the run without a name are left alone.");
    }

    [Theory]
    [InlineData("queued")]
    [InlineData("in_progress")]
    [InlineData(null)]
    public async Task A_run_that_has_not_completed_is_reported_and_not_rerun(string? status)
    {
        // Arrange
        using var scenario = new PullRequestRunsScenario();
        scenario.Runs[1] = scenario.Runs[1] with { Status = status, Conclusion = null };

        // Act
        var outcomes = await scenario.Rerun("PR Metadata", "Validation");

        // Assert
        outcomes.ShouldBe([new("PR Metadata", 100, true), new("Validation", 200, false)]);
        scenario.Requests.ShouldNotContain(PullRequestRunsScenario.RerunRequest(200));
    }

    [Fact]
    public async Task A_workflow_without_a_run_is_reported_and_the_others_are_rerun()
    {
        // Arrange
        using var scenario = new PullRequestRunsScenario();

        // Act
        var outcomes = await scenario.Rerun("Missing", "Validation");

        // Assert
        outcomes.ShouldBe([new("Missing", null, false), new("Validation", 200, true)]);
        scenario.Requests.ShouldBe(["GET " + PullRequestRunsScenario.ListRequest, PullRequestRunsScenario.RerunRequest(200)]);
    }

    [Fact]
    public async Task A_workflow_that_is_named_twice_is_rerun_once()
    {
        // Arrange
        using var scenario = new PullRequestRunsScenario();

        // Act
        var outcomes = await scenario.Rerun("Validation", "Validation");

        // Assert
        outcomes.ShouldBe([new("Validation", 200, true)]);
    }

    [Fact]
    public async Task A_refused_rerun_names_the_request_and_the_status()
    {
        // Arrange
        using var scenario = new PullRequestRunsScenario { RerunStatus = HttpStatusCode.Forbidden };
        Func<Task> rerun = async () => await scenario.Rerun("PR Metadata");

        // Act
        var exception = await rerun.ShouldThrow<HttpRequestException>();

        // Assert
        exception.Message.ShouldBe("POST https://api.github.com/repos/owner/name/actions/runs/100/rerun returned 403 Forbidden.");
    }

    [Fact]
    public async Task The_commit_is_escaped_in_the_list_request()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, """{"workflow_runs":[]}""");
        using var runs = CancelledRunScenario.CreateClient(handler);

        // Act
        var outcomes = await runs.RerunPullRequestRuns("a&b", ["Validation"], TestContext.Current.CancellationToken);

        // Assert
        outcomes.ShouldBe([new("Validation", null, false)]);
        var request = handler.Requests.ShouldHaveSingleItem();
        request.Message.RequestUri!.Query.ShouldBe("?event=pull_request&head_sha=a%26b&per_page=100");
    }
}
