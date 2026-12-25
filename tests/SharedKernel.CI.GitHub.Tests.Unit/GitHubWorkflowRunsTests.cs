using System.Net;

namespace SharedKernel.CI.GitHub.Tests.Unit;

/// <summary>Guards which cancelled workflow runs are rerun: only the newest duplicate on the head of an open pull request.</summary>
public sealed class GitHubWorkflowRunsTests
{
    [Fact]
    public async Task The_newest_run_that_an_older_duplicate_cancelled_is_rerun_as_a_whole()
    {
        // Arrange
        using var scenario = new CancelledRunScenario();

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveRerun(scenario);
        scenario.RequestedMethods.ShouldBe(["GET Bearer secret", "GET Bearer secret", "GET Bearer secret", "POST Bearer secret"]);
    }

    [Theory]
    [InlineData("in_progress", null)]
    [InlineData("completed", "failure")]
    [InlineData("completed", "cancelled")]
    public async Task The_newest_run_is_rerun_whatever_the_older_duplicate_came_to(string status, string? conclusion)
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.OtherRuns[0] = scenario.OtherRuns[0] with { Status = status, Conclusion = conclusion, UpdatedAt = CancelledRunScenario.Start };

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveRerun(scenario);
    }

    [Fact]
    public async Task A_run_that_is_still_alive_counts_as_the_duplicate_whenever_it_last_changed()
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.OtherRuns[0] = scenario.OtherRuns[0] with { Status = "queued", Conclusion = null, UpdatedAt = CancelledRunScenario.Start.AddMinutes(-5) };

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveRerun(scenario);
    }

    [Theory]
    [InlineData("success")]
    [InlineData("cancelled")]
    public async Task A_run_with_a_newer_run_stays_cancelled(string newerConclusion)
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.OtherRuns.Add(CancelledRunScenario.CreateRun(300) with { Conclusion = newerConclusion });

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveLeftCancelled(scenario, "run 300 is newer");
    }

    [Fact]
    public async Task A_newer_run_that_an_ignored_label_event_skipped_does_not_decide()
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.OtherRuns.Add(CancelledRunScenario.CreateRun(300) with { Conclusion = "skipped" });

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveRerun(scenario);
    }

    [Fact]
    public async Task A_lone_cancelled_run_stays_cancelled()
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.OtherRuns.Clear();

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveLeftCancelled(scenario, "no other run");
    }

    [Fact]
    public async Task A_run_beside_a_skipped_label_run_is_a_lone_run()
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.OtherRuns[0] = scenario.OtherRuns[0] with { Conclusion = "skipped" };

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveLeftCancelled(scenario, "no other run");
    }

    [Fact]
    public async Task A_run_that_started_after_every_older_run_ended_stays_cancelled()
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.OtherRuns[0] = scenario.OtherRuns[0] with { UpdatedAt = CancelledRunScenario.Start.AddSeconds(-1) };

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveLeftCancelled(scenario, "no other run");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2222222222222222222222222222222222222222")]
    public async Task A_commit_that_is_no_longer_the_head_of_an_open_pull_request_stays_cancelled(string? currentHead)
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.OpenPullRequestHeads.Clear();
        if (currentHead is not null)
        {
            scenario.OpenPullRequestHeads.Add(currentHead);
        }

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveLeftCancelled(scenario, "not the head of an open pull request");
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    [InlineData(4, false)]
    public async Task Only_a_run_below_the_third_attempt_is_rerun(int attempt, bool expected)
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.Run = scenario.Run with { RunAttempt = attempt };

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.Rerun.ShouldBe(expected, outcome.Reason);
    }

    [Theory]
    [InlineData("push", "completed", "cancelled", "not a pull_request run")]
    [InlineData("pull_request_target", "completed", "cancelled", "not a pull_request run")]
    [InlineData("pull_request", "completed", "failure", "not cancelled")]
    [InlineData("pull_request", "in_progress", null, "not cancelled")]
    public async Task Another_kind_of_run_is_refused_after_one_request(string eventName, string status, string? conclusion, string reason)
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.Run = scenario.Run with { Event = eventName, Status = status, Conclusion = conclusion };

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveLeftCancelled(scenario, reason);
        scenario.RequestedUrls.Count().ShouldBe(1);
    }

    [Theory]
    [InlineData("fork/name")]
    [InlineData(null)]
    public async Task A_run_of_a_fork_is_refused_after_one_request(string? headRepository)
    {
        // Arrange
        using var scenario = new CancelledRunScenario();
        scenario.Run = scenario.Run with { HeadRepository = headRepository is null ? null : new WorkflowRunRepository(headRepository) };

        // Act
        var outcome = await scenario.Rerun();

        // Assert
        outcome.ShouldHaveLeftCancelled(scenario, "not in this repository");
        scenario.RequestedUrls.Count().ShouldBe(1);
    }

    [Fact]
    public async Task A_refused_rerun_names_the_request_and_the_status()
    {
        // Arrange
        using var scenario = new CancelledRunScenario { RerunStatus = HttpStatusCode.Forbidden };
        Func<Task> rerun = async () => await scenario.Rerun();

        // Act
        var exception = await rerun.ShouldThrow<HttpRequestException>();

        // Assert
        exception.Message.ShouldBe("POST https://api.github.com/repos/owner/name/actions/runs/200/rerun returned 403 Forbidden.");
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("<html>")]
    public async Task An_answer_that_is_not_a_run_is_refused(string json)
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        handler.EnqueueJson(HttpStatusCode.OK, json);
        using var runs = CancelledRunScenario.CreateClient(handler);
        Func<Task> rerun = async () => await runs.RerunCancelledDuplicate(5, TestContext.Current.CancellationToken);

        // Act
        var exception = await rerun.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldStartWith("GET https://api.github.com/repos/owner/name/actions/runs/5 returned ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_request_that_times_out_names_itself()
    {
        // Arrange
        using var handler = TestHttpMessageHandler.FromException(new OperationCanceledException());
        using var runs = CancelledRunScenario.CreateClient(handler);
        Func<Task> rerun = async () => await runs.RerunCancelledDuplicate(5, TestContext.Current.CancellationToken);

        // Act
        var exception = await rerun.ShouldThrow<TimeoutException>();

        // Assert
        exception.Message.ShouldBe("GET https://api.github.com/repos/owner/name/actions/runs/5 did not finish within 60 seconds.");
    }

    [Fact]
    public async Task A_run_ID_that_is_not_positive_sends_no_request()
    {
        // Arrange
        using var handler = new TestHttpMessageHandler();
        using var runs = CancelledRunScenario.CreateClient(handler);
        Func<Task> rerun = async () => await runs.RerunCancelledDuplicate(0, TestContext.Current.CancellationToken);

        // Act
        var exception = await rerun.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe("runId");
        handler.Requests.ShouldBeEmpty();
    }
}
