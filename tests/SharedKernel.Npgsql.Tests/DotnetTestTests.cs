using System.Diagnostics;
using SharedKernel.TestServices.Host;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests the test runner command and the environment inherited by the suite.</summary>
public sealed class DotnetTestTests
{
    [Fact]
    public void Arguments_and_relative_paths_are_forwarded_from_the_callers_working_directory()
    {
        // Arrange
        string[] arguments = ["--solution", "../other directory/Suite.slnx", "-c", "Release", "--no-build", "--no-restore", "-p:RepositoryTargetFramework=net99.0"];

        // Act
        var command = DotnetTest.CreateStartInfo(arguments, []);

        // Assert
        command.ArgumentList.ToArray().ShouldBe(arguments.Prepend("test").ToArray());
        command.WorkingDirectory.ShouldBeEmpty();
        command.UseShellExecute.ShouldBeFalse();
        command.RedirectStandardOutput.ShouldBeFalse();
        command.RedirectStandardError.ShouldBeFalse();
    }

    [Fact]
    public void Each_child_receives_its_own_service_environment()
    {
        // Arrange
        var variables = SharedTestServices.Variables;
        var parentValue = Environment.GetEnvironmentVariable(variables[0]);

        // Act
        var first = DotnetTest.CreateStartInfo([], [(variables[0], "first postgres"), (variables[1], "first redis"), (variables[2], "first website")]);
        var second = DotnetTest.CreateStartInfo([], [(variables[0], "second postgres")]);

        // Assert
        first.Environment[variables[0]].ShouldBe("first postgres");
        first.Environment[variables[1]].ShouldBe("first redis");
        first.Environment[variables[2]].ShouldBe("first website");
        second.Environment[variables[0]].ShouldBe("second postgres");
        first.ArgumentList.ShouldHaveSingleItem().ShouldBe("test");
        first.Environment.ContainsKey("GH_TOKEN").ShouldBeFalse();
        first.Environment.ContainsKey("GITHUB_TOKEN").ShouldBeFalse();
        string.Equals(parentValue, Environment.GetEnvironmentVariable(variables[0]), StringComparison.Ordinal).ShouldBeTrue();
    }

    [Fact]
    public async Task An_already_cancelled_run_returns_the_callers_cancellation()
    {
        // Arrange
        var token = new CancellationToken(canceled: true);

        // Act
        Func<Task> run = () => DotnetTest.Run([], [], token);
        var failure = await run.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        failure.CancellationToken.ShouldBe(token);
    }

    [Fact(SkipType = typeof(StandInSuite), SkipWhen = nameof(StandInSuite.IsUnavailable), Skip = StandInSuite.UnavailableReason)]
    public async Task A_failing_suite_returns_its_exit_code_after_the_services_are_stopped()
    {
        // Arrange
        var stops = 0;
        ProcessStartInfo? suite = null;
        await using var output = new InvariantStringWriter();

        // Act
        var exitCode = await DotnetTest.RunWithServices(
            ["--solution", "Suite.slnx"],
            _ => Task.FromResult(StandInSuite.Services(() => stops++)),
            output,
            TestContext.Current.CancellationToken,
            startInfo =>
            {
                suite = startInfo;
                return StandInSuite.Shell("exit 7");
            });

        // Assert
        exitCode.ShouldBe(7, "the workflow step fails with the code of the suite");
        stops.ShouldBe(1, "a failed suite must not leave the containers running");
        suite.ShouldNotBeNull().Environment[SharedTestServices.Variables[0]].ShouldBe("postgres value");
        suite.ArgumentList.ToArray().ShouldBe(["test", "--solution", "Suite.slnx"]);
        output.ToString().ShouldBe("The test services started the containers postgres, umami and hand over " + SharedTestServices.Variables[0] + ".\n");
    }

    [Fact(SkipType = typeof(StandInSuite), SkipWhen = nameof(StandInSuite.IsUnavailable), Skip = StandInSuite.UnavailableReason)]
    public async Task Cancelling_a_running_suite_ends_its_process_and_stops_the_services()
    {
        // Arrange
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var stops = 0;
        var started = new TaskCompletionSource<Process>(TaskCreationOptions.RunContinuationsAsynchronously);

        // Act
        var run = DotnetTest.RunWithServices(
            [],
            _ => Task.FromResult(StandInSuite.Services(() => stops++)),
            TextWriter.Null,
            cancellation.Token,
            _ =>
            {
                var process = StandInSuite.Shell("sleep 600");
                started.SetResult(process);
                return process;
            });
        var suite = await started.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        var suiteId = suite.Id;
        await cancellation.CancelAsync();
        Func<Task> wait = () => run;
        var failure = await wait.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        failure.CancellationToken.ShouldBe(cancellation.Token);
        stops.ShouldBe(1, "a cancelled suite must not leave the containers running");
        StandInSuite.IsRunning(suiteId).ShouldBeFalse("the suite's process tree ends before the services stop");
    }

    [Fact]
    public async Task Services_that_do_not_start_run_no_suite_and_report_their_own_failure()
    {
        // Arrange
        var suites = 0;

        // Act
        Func<Task> run = () => DotnetTest.RunWithServices(
            [],
            static _ => Task.FromException<StartedTestServices>(new InvalidOperationException("no container runtime")),
            TextWriter.Null,
            TestContext.Current.CancellationToken,
            _ =>
            {
                suites++;
                return StandInSuite.Shell("exit 0");
            });
        var failure = await run.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldBe("no container runtime");
        suites.ShouldBe(0);
    }
}
