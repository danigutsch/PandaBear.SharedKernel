using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.RepoConfig.Tests;

/// <summary>Tests that a completed isolated run verifies its private engine stays quiescent through teardown.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class IsolatedPodmanQuiescenceTests
{
    private const int OwnedPid = 424242;
    private static readonly TimeSpan ShortWait = TimeSpan.FromMilliseconds(500);

    /// <summary>Gets whether the host can resolve the signal command the teardown uses.</summary>
    public static bool Linux => OperatingSystem.IsLinux();

    [Fact(SkipUnless = nameof(Linux), Skip = "Signalling the private DNS daemon requires Linux.")]
    public async Task A_completed_run_ends_its_own_lingering_dns_daemon_and_leaves_another_runs_daemon_alone()
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext { OwnedProcessWait = ShortWait };
        using var otherRun = new TemporaryDirectory();
        var runner = ScriptedProcessRunner.Answering(_ =>
        {
            context.AddDnsServer(OwnedPid, context.RunRoots[^1]);
            context.AddDnsServer(OwnedPid + 1, otherRun.Path);
            return new ProcessOutput(0, string.Empty);
        });

        // Act
        var result = await context.RunCommand(runner);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Error.ShouldContain(
            "The private aardvark-dns PID(s) 424242 outlived container teardown; a reload of the empty configuration ended them.",
            StringComparison.Ordinal);
        context.Signals.ShouldBe(["HUP 424242"], "only this run's daemon is signalled, with the reload netavark itself sends");
        context.IsRunning(OwnedPid + 1).ShouldBeTrue("another run's daemon must be left alone");
        Directory.Exists(context.Roots.ShouldHaveSingleItem()).ShouldBeFalse();
    }

    [Fact(SkipUnless = nameof(Linux), Skip = "Signalling the private DNS daemon requires Linux.")]
    public async Task A_dns_daemon_that_survives_reload_and_termination_fails_the_run()
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext { OwnedProcessWait = ShortWait, IgnoreSignals = true };
        var runner = ScriptedProcessRunner.Answering(_ =>
        {
            context.AddDnsServer(OwnedPid, context.RunRoots[^1]);
            return new ProcessOutput(0, string.Empty);
        });

        // Act
        var result = await context.RunCommand(runner);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("424242 outlived container teardown and still run after SIGTERM.", StringComparison.Ordinal);
        context.Signals.ShouldBe(["HUP 424242", "TERM 424242"]);
        Directory.Exists(context.Roots.ShouldHaveSingleItem()).ShouldBeTrue("the files of an engine whose daemon still runs are kept");
    }

    [Fact(SkipUnless = nameof(Linux), Skip = "Signalling the private DNS daemon requires Linux.")]
    public async Task A_cancelled_run_never_signals_its_dns_daemon()
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext { OwnedProcessWait = ShortWait, DeleteRetainedRoots = true };
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var child = new ProcessStartInfo(context.Executable);
        var runner = new ScriptedProcessRunner(async (_, _, ct) =>
        {
            context.AddDnsServer(OwnedPid, context.RunRoots[^1]);
            await cancellation.CancelAsync();
            return await Task.FromCanceled<ProcessOutput>(ct);
        });

        // Act
        Func<Task> run = () => IsolatedPodman.Run(
            context.Host, context.ImageStore, "slirp4netns", child, runner, TextWriter.Null, TextWriter.Null, cancellation.Token);

        // Assert
        _ = await run.ShouldThrow<TaskCanceledException>();
        context.Signals.ShouldBeEmpty("a forced stop keeps its existing teardown");
    }

    [Fact]
    public async Task A_completed_run_fails_when_a_late_engine_call_recreates_its_private_paths_after_removal()
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext { OwnedProcessWait = ShortWait };
        using var lateCall = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        Task? recreation = null;
        var runner = ScriptedProcessRunner.Answering(run =>
        {
            var root = Path.GetDirectoryName(run.StartInfo.Environment["CONTAINERS_STORAGE_CONF"]!)!;
            recreation = IsolatedPodmanLateCallers.RecreateAfterRemoval(Path.Combine(root, "libpod", "alive"), lateCall.Token);
            return new ProcessOutput(0, string.Empty);
        });

        // Act
        var result = await context.RunCommand(runner);
        await lateCall.CancelAsync();
        await recreation.ShouldNotBeNull().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);

        // Assert
        result.ExitCode.ShouldBe(1, "a successful child must not hide an engine that was not quiescent through teardown");
        result.Error.ShouldContain("recreated after removal", StringComparison.Ordinal);
        result.Error.ShouldContain($"retained private engine files at {context.Roots.ShouldHaveSingleItem()}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(17, 17)]
    public async Task An_owned_compiler_server_that_outlives_the_run_is_reported_and_keeps_the_engine_files(int childExitCode, int expectedExitCode)
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext { OwnedProcessWait = ShortWait };
        var runner = ScriptedProcessRunner.Answering(run =>
        {
            context.AddProcess(OwnedPid, "VBCSCompiler", IsolatedPodmanLateCallers.OwnedEnvironment(run.StartInfo), ["/usr/lib/dotnet/dotnet", "VBCSCompiler.dll"]);
            return new ProcessOutput(childExitCode, string.Empty);
        });

        // Act
        var result = await context.RunCommand(runner);

        // Assert
        result.ExitCode.ShouldBe(expectedExitCode, "the child's failure stays primary and a success becomes a failure");
        result.Error.ShouldContain("Owned processes still run after the private engine teardown: 424242 (VBCSCompiler).", StringComparison.Ordinal);
        Directory.Exists(context.Roots.ShouldHaveSingleItem()).ShouldBeTrue("files of an engine that is still in use are kept");
        context.Operations.ShouldContain("image rm --all");
    }

    [Fact]
    public async Task An_owned_process_found_by_its_private_engine_paths_on_the_command_line_is_reported()
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext { OwnedProcessWait = ShortWait };
        var runner = ScriptedProcessRunner.Answering(run =>
        {
            var graph = Path.Combine(Path.GetDirectoryName(run.StartInfo.Environment["CONTAINERS_STORAGE_CONF"]!)!, "graph");
            context.AddProcess(OwnedPid, "podman", ["PATH=/usr/bin"], ["/usr/bin/podman", "--root", graph, "container", "cleanup"]);
            return new ProcessOutput(0, string.Empty);
        });

        // Act
        var result = await context.RunCommand(runner);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("424242 (podman)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unrelated_processes_and_the_wrapper_itself_are_left_alone()
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext { OwnedProcessWait = ShortWait };
        var runner = ScriptedProcessRunner.Answering(run =>
        {
            var root = Path.GetDirectoryName(run.StartInfo.Environment["CONTAINERS_STORAGE_CONF"]!)!;
            context.AddProcess(OwnedPid, "VBCSCompiler", ["CONTAINERS_CONF=/tmp/another-engine/containers.conf"], ["VBCSCompiler"]);
            context.AddProcess(OwnedPid + 1, "ls", ["PATH=/usr/bin"], ["/usr/bin/ls", root + "-sibling"]);
            context.AddProcess(Environment.ProcessId, "wrapper", IsolatedPodmanLateCallers.OwnedEnvironment(run.StartInfo), ["dotnet", "repo"]);
            return new ProcessOutput(0, string.Empty);
        });

        // Act
        var result = await context.RunCommand(runner);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Error.ShouldBeEmpty();
        Directory.Exists(context.Roots.ShouldHaveSingleItem()).ShouldBeFalse();
    }

    [Fact]
    public async Task An_owned_process_that_exits_during_teardown_is_waited_for()
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext { OwnedProcessWait = TimeSpan.FromSeconds(30) };
        var runner = ScriptedProcessRunner.Answering(run =>
        {
            context.AddProcess(OwnedPid, "dcp", IsolatedPodmanLateCallers.OwnedEnvironment(run.StartInfo), ["dcp", "start-apiserver"]);
            return new ProcessOutput(0, string.Empty);
        });
        var exiting = Task.Run(
            async () =>
            {
                while (!context.Operations.Contains("image rm --all"))
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(5), TestContext.Current.CancellationToken);
                }

                await Task.Delay(TimeSpan.FromMilliseconds(300), TestContext.Current.CancellationToken);
                context.RemoveProcess(OwnedPid);
            },
            TestContext.Current.CancellationToken);

        // Act
        var result = await context.RunCommand(runner);
        await exiting;

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        Directory.Exists(context.Roots.ShouldHaveSingleItem()).ShouldBeFalse();
    }

    [Fact]
    public async Task A_cancelled_run_keeps_its_forced_stop_teardown_with_an_owned_leftover()
    {
        // Arrange
        using var context = new IsolatedPodmanTestContext { OwnedProcessWait = ShortWait };
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var child = new ProcessStartInfo(context.Executable);
        var runner = new ScriptedProcessRunner(async (startInfo, _, ct) =>
        {
            context.AddProcess(OwnedPid, "VBCSCompiler", IsolatedPodmanLateCallers.OwnedEnvironment(startInfo), ["VBCSCompiler"]);
            await cancellation.CancelAsync();
            return await Task.FromCanceled<ProcessOutput>(ct);
        });

        // Act
        Func<Task> run = () => IsolatedPodman.Run(
            context.Host, context.ImageStore, "slirp4netns", child, runner, TextWriter.Null, TextWriter.Null, cancellation.Token);

        // Assert
        _ = await run.ShouldThrow<TaskCanceledException>();
        Directory.Exists(context.Roots.ShouldHaveSingleItem()).ShouldBeFalse("a forced stop keeps its existing teardown");
    }
}
