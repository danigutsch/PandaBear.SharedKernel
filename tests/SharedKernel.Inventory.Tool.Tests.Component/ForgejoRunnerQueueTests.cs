namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the queue check refuses while jobs wait or run and never reads an unreadable answer as idle.</summary>
public sealed class ForgejoRunnerQueueTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_empty_queue_is_ok_whatever_the_mode_and_the_null_body_is_not_a_failure(bool refuse)
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await ForgejoRunnerSteps.Queue(f, refuse);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK the forge has no job running and none queued", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Waiting_and_running_jobs_are_listed_and_are_only_news_without_the_refusal_flag()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddJob("waiting", "build", run: 4, repository: 9);
        f.Forge.Runners.AddJob("running", "test\u001b[2J", run: 5);

        // Act
        var result = await ForgejoRunnerSteps.Queue(f, refuse: false);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("  waiting build (run 4, repo_id 9)", StringComparison.Ordinal);
        result.Output.ShouldContain("  running test [2J (run 5, repo_id 3)", StringComparison.Ordinal);
        result.Output.ShouldContain("NOTE 2 unfinished job(s) above", StringComparison.Ordinal);
        result.Output.ShouldNotContain("\u001b", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("waiting")]
    [InlineData("running")]
    public async Task Any_unfinished_job_is_refused_when_asked_to(string status)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddJob(status, "build");

        // Act
        var result = await ForgejoRunnerSteps.Queue(f, refuse: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("REFUSING: 1 job(s) are running or waiting at the forge", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("shape")]
    [InlineData("object")]
    public async Task An_unreadable_answer_is_never_read_as_idle(string flaw)
    {
        // Arrange
        using var f = new ForgejoFixture();
        if (flaw == "status")
        {
            f.Forge.Fail("GET", "admin/actions/runners/jobs", System.Net.HttpStatusCode.InternalServerError);
        }
        else
        {
            f.Forge.Replace("admin/actions/runners/jobs", flaw == "shape" ? "[1, 2]" : "{\"jobs\": []}");
        }

        // Act
        var result = await ForgejoRunnerSteps.Queue(f, refuse: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldNotContain("OK the forge has no job", StringComparison.Ordinal);
        result.Output.ShouldContain("did not confirm", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_queue_check_needs_no_runners_section_and_a_wrong_token_is_a_failure()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var wrong = await ForgejoRunnerSteps.Queue(f, refuse: false, token: "wrong-token");

        // Assert
        wrong.ShouldNotLeakSecrets();
        wrong.ExitCode.ShouldBe(2);
        wrong.Output.ShouldContain("HTTP 401", StringComparison.Ordinal);
    }
}
