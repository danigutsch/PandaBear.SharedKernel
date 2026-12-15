using System.Text.Json;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Guards the <c>write-run-manifest</c> and <c>resolve-base</c> commands that replace the shell snippets of a CI workflow.</summary>
public sealed class CiRunManifestTests
{
    private const string Commit = "bdaf5366db2f94d124b955354b428d63a71bc7d3";
    private const string Head = "febdf46577b3fbf185123dcae7c1c6526fee9bf1";

    [Theory]
    [InlineData("true", "failure", "cancelled", JsonValueKind.True, Head)]
    [InlineData("false", "skipped", "success", JsonValueKind.False, Head)]
    [InlineData("", "skipped", "failure", JsonValueKind.Null, "")]
    [InlineData("unexpected", "skipped", "failure", JsonValueKind.Null, "")]
    [InlineData("true", "success", "success", JsonValueKind.True, "")]
    public async Task Manifest_records_the_workflow_attempt_and_its_job_results(
        string buildRequired, string testResult, string gateResult, JsonValueKind buildKind, string pullRequestHead)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new RepositoryTestScope();

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Root,
            ManifestArguments.Create(Commit, buildRequired, pullRequestHead, $"test-slices={testResult}", $"quality-gate={gateResult}"),
            new ProcessLog().Run,
            ct);

        // Assert
        result.ExitCode.ShouldBe(0);
        var output = await File.ReadAllTextAsync(Path.Combine(scope.Root, "TestResults", "ci-manifest.json"), ct);
        using var manifest = JsonDocument.Parse(output);
        var root = manifest.RootElement;
        root.GetProperty("schemaVersion").GetInt32().ShouldBe(1);
        root.GetProperty("workflow").GetString().ShouldBe("CI");
        root.GetProperty("runId").GetString().ShouldBe("123456");
        root.GetProperty("runAttempt").GetInt32().ShouldBe(2);
        root.GetProperty("event").GetString().ShouldBe("pull_request");
        root.GetProperty("checkedCommit").GetString().ShouldBe(Commit);
        root.GetProperty("pullRequestHead").GetString().ShouldBe(string.IsNullOrEmpty(pullRequestHead) ? null : pullRequestHead);
        root.GetProperty("buildRequired").ValueKind.ShouldBe(buildKind);
        var jobs = root.GetProperty("jobResults");
        jobs.GetProperty("test-slices").GetString().ShouldBe(testResult);
        jobs.GetProperty("quality-gate").GetString().ShouldBe(gateResult);
    }

    [Theory]
    [InlineData("quality-gate=passed", "must be success, failure, cancelled or skipped")]
    [InlineData("Quality Gate=success", "job name starts with a lowercase letter")]
    [InlineData("=success", "takes <job>=<result>")]
    public async Task Manifest_refuses_a_job_result_it_cannot_trust(string job, string message)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new RepositoryTestScope();

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ManifestArguments.Create(Commit, "true", "", job), new ProcessLog().Run, ct);

        // Assert
        result.ExitCode.ShouldNotBe(0);
        var text = result.Output + result.Error;
        text.ShouldContain(message, StringComparison.Ordinal);
        File.Exists(Path.Combine(scope.Root, "TestResults", "ci-manifest.json")).ShouldBeFalse();
    }

    [Fact]
    public async Task Manifest_refuses_a_job_listed_twice()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new RepositoryTestScope();

        // Act
        var result = await RepositoryToolInvocation.Run(scope.Root, ManifestArguments.Create(Commit, "true", "", "lint=success", "lint=failure"), new ProcessLog().Run, ct);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("each job once", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_pull_request_compares_with_the_first_parent_of_its_merge_commit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new RepositoryTestScope();
        var processes = new ProcessLog(static (_, _, _) => Task.FromResult(Commit + "\n"));

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Root, ["resolve-base", "--event", "pull_request", "--github-output", "output.txt"], processes.Run, ct);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.Trim().ShouldBe(Commit);
        processes.Commands.ShouldHaveSingleItem().ShouldContain("HEAD^1", StringComparison.Ordinal);
        var written = await File.ReadAllTextAsync(Path.Combine(scope.Root, "output.txt"), ct);
        written.ShouldBe($"base_sha={Commit}{Environment.NewLine}");
    }

    [Theory]
    [InlineData("push", Commit, "", Commit)]
    [InlineData("merge_group", "", Head, Head)]
    [InlineData("schedule", Commit, Head, "")]
    [InlineData("workflow_dispatch", "", "", "")]
    [InlineData("push", "", "", "")]
    public async Task Other_events_take_their_own_revision_or_select_everything(string eventName, string pushBefore, string mergeGroupBase, string expected)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new RepositoryTestScope();
        var processes = new ProcessLog();

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Root, ["resolve-base", "--event", eventName, "--push-before", pushBefore, "--merge-group-base", mergeGroupBase], processes.Run, ct);

        // Assert
        result.ExitCode.ShouldBe(0);
        result.Output.Trim().ShouldBe(expected);
        processes.Calls.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("a b\nsecret=1")]
    [InlineData("HEAD~1")]
    public async Task A_revision_that_is_not_an_object_ID_is_refused_before_it_reaches_an_output_file(string revision)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var scope = new RepositoryTestScope();

        // Act
        var result = await RepositoryToolInvocation.Run(
            scope.Root, ["resolve-base", "--event", "push", "--push-before", revision, "--github-output", "output.txt"], new ProcessLog().Run, ct);

        // Assert
        result.ExitCode.ShouldBe(2);
        File.Exists(Path.Combine(scope.Root, "output.txt")).ShouldBeFalse();
    }
}
