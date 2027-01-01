using System.Diagnostics;
using SharedKernel.Processes;
using static SharedKernel.DevContainers.ResourceBudgetGuard;

namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>Runs the real outer guard over a child relay and a Podman wrapper backed by a scripted engine.</summary>
internal sealed class ResourceBudgetPodmanCompositionFixture : IAsyncDisposable
{
    /// <summary>The private readiness marker passed only to the launched fixture process.</summary>
    public const string MarkerVariable = "SHAREDKERNEL_PODMAN_BUDGET_FIXTURE_MARKER";

    private const string RoleVariable = "SHAREDKERNEL_PODMAN_BUDGET_FIXTURE_ROLE";
    private const string FailCleanupVariable = "SHAREDKERNEL_PODMAN_BUDGET_FIXTURE_FAIL_CLEANUP";
    private const string CleanupBeforeStopVariable = "SHAREDKERNEL_PODMAN_BUDGET_FIXTURE_CLEANUP_BEFORE_STOP";
    private const string RejectedSuffix = ".next-rejected";
    private const string ControlPattern = "sharedkernel-budget-abort-*";
    private const string StopName = "stop";
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(20);
    private readonly TemporaryDirectory _directory = new();
    private readonly Process _sibling;
    private readonly string _ready;
    private readonly bool _failCleanup;
    private readonly bool _cleanupBeforeStop;

    /// <summary>Creates the owned directory and a short-lived process outside the guarded command tree.</summary>
    public ResourceBudgetPodmanCompositionFixture(bool failCleanup, bool cleanupBeforeStop)
    {
        _failCleanup = failCleanup;
        _cleanupBeforeStop = cleanupBeforeStop;
        _ready = Path.Combine(_directory.Path, "engine-ready");
        var runtime = Directory.CreateDirectory(Path.Combine(_directory.Path, "runtime"));
        CallerMarker = Path.Combine(runtime.FullName, "caller-owned");
        File.WriteAllText(CallerMarker, "retained");
        _sibling = ProcessTree.Start(new ProcessStartInfo("/bin/sleep") { UseShellExecute = false, ArgumentList = { "30" } });
    }

    /// <summary>Gets whether the process outside the guard's ownership is still running.</summary>
    public bool SiblingIsRunning => !_sibling.HasExited;

    /// <summary>Gets the unrelated file in the caller-owned runtime parent.</summary>
    public string CallerMarker { get; }

    /// <summary>Gets the proof that a serial successor was refused before engine creation.</summary>
    public string NextEngineRejectedMarker => _ready + RejectedSuffix;

    /// <summary>Gets whether the guard retained the exact adverse engine receipt for diagnosis.</summary>
    public bool HasRetainedCleanupReceipt =>
        Directory.EnumerateDirectories(_directory.Path, ControlPattern)
            .Any(path => Directory.EnumerateFiles(path, "*.retained").Any());

    /// <summary>Advances deterministic samples only after the actual nested workload enters the private workspace.</summary>
    public async Task<Report> TripBudget(ResourceBudgetLimits limits, Func<Sample> measure, bool cooperate, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(Deadline);
        return await Run(limits, measure, WaitForReady,
            async ct => await ResourceBudgetProcess.Run(CreateWorker(_ready, "relay", _failCleanup, _cleanupBeforeStop), cooperate, ct), deadline.Token);
    }

    /// <summary>Reads the private paths the nested wrapper reported immediately before the guard trip.</summary>
    public async Task<(string Graph, string Runtime)> ReadVerifiedRoots(CancellationToken ct)
    {
        var roots = await File.ReadAllLinesAsync(_ready, ct);
        roots.Length.ShouldBe(2);
        Path.GetDirectoryName(roots[0]).ShouldBe(_directory.Path);
        Path.GetDirectoryName(roots[1]).ShouldBe(Path.GetDirectoryName(CallerMarker));
        return (roots[0], roots[1]);
    }

    /// <summary>Runs a relay or the nested Podman command, depending on which fixture process was launched.</summary>
    public static async Task RunWorker(string marker, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(Deadline);
        var role = Environment.GetEnvironmentVariable(RoleVariable);
        var failCleanup = string.Equals(Environment.GetEnvironmentVariable(FailCleanupVariable), "1", StringComparison.Ordinal);
        var cleanupBeforeStop = string.Equals(Environment.GetEnvironmentVariable(CleanupBeforeStopVariable), "1", StringComparison.Ordinal);
        if (role == "relay")
        {
            var relay = new SystemProcessRunner();
            var engine = relay.Run(CreateWorker(marker, "engine", failCleanup, cleanupBeforeStop), forward: null, deadline.Token);
            var stopped = WaitForStop(Path.GetDirectoryName(marker)!, deadline.Token);
            if (!cleanupBeforeStop && await Task.WhenAny(engine, stopped) == stopped)
            {
                // WHY: The successor runs in the relay as soon as the guard stops. Launching another test host after the
                // engine exits would spend the guard's bounded relay-exit grace and make the observed exit timing vary.
                await stopped;
                await RejectSuccessor(marker, deadline.Token);
            }

            var first = await engine;
            first.ExitCode.ShouldBe(0, first.StandardError + first.StandardOutput);
            await stopped;
            return;
        }

        using var context = new IsolatedPodmanTestContext
        {
            DeleteRetainedRoots = false,
            FailOperation = failCleanup ? "rm --all --force --time 0" : null,
        };
        var runtimeParent = Path.Combine(Path.GetDirectoryName(marker)!, "runtime");
        var pending = marker + ".pending";
        var runner = new ScriptedProcessRunner(async (_, _, ct) =>
        {
            var graph = context.Roots.ShouldHaveSingleItem();
            var runtime = Path.GetDirectoryName(context.RunRoots.ShouldHaveSingleItem())!;
            Directory.Exists(graph).ShouldBeTrue();
            Directory.Exists(runtime).ShouldBeTrue();
            await File.WriteAllLinesAsync(pending, [graph, runtime], ct);
            if (cleanupBeforeStop)
            {
                return new ProcessOutput(17, string.Empty);
            }

            File.Move(pending, marker);
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new ProcessOutput(0, string.Empty);
        });
        var command = await context.RunCommand(["--runtime-parent", runtimeParent], [context.Executable], deadline.Token, runner);
        command.ExitCode.ShouldBe(cleanupBeforeStop ? 17 : 130, command.Error);
        if (cleanupBeforeStop)
        {
            File.Move(pending, marker);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await ProcessTree.Terminate(_sibling, TimeSpan.FromSeconds(2));
        _sibling.Dispose();
        _directory.Dispose();
    }

    private async Task WaitForReady(CancellationToken ct) => await WaitForMarker(_ready, ct);

    /// <summary>Runs a later isolated step that must see the guard stop before it opens a workspace.</summary>
    private static async Task RejectSuccessor(string marker, CancellationToken ct)
    {
        using var context = new IsolatedPodmanTestContext { DeleteRetainedRoots = false };
        var runtimeParent = Path.Combine(Path.GetDirectoryName(marker)!, "runtime");
        var notLaunched = ScriptedProcessRunner.Throwing(new InvalidOperationException("A stopped recipe cannot start another engine."));
        var rejected = await context.RunCommand(["--runtime-parent", runtimeParent], [context.Executable], ct, notLaunched);
        rejected.ExitCode.ShouldBe(130, rejected.Error);
        context.Operations.ShouldBeEmpty();
        await File.WriteAllTextAsync(marker + RejectedSuffix, "not started", ct);
    }

    private static async Task WaitForStop(string directory, CancellationToken ct)
    {
        while (!Directory.EnumerateDirectories(directory, ControlPattern).Any(control => File.Exists(Path.Combine(control, StopName))))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), ct);
        }
    }

    private static async Task WaitForMarker(string marker, CancellationToken ct)
    {
        while (!File.Exists(marker))
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), ct);
        }
    }

    private static ProcessStartInfo CreateWorker(string marker, string role, bool failCleanup, bool cleanupBeforeStop)
    {
        var start = DotnetStartInfo.Create(Environment.CurrentDirectory, []);
        start.RedirectStandardError = false;
        start.RedirectStandardOutput = false;
        start.ArgumentList.Add(typeof(ResourceBudgetPodmanCompositionFixture).Assembly.Location);
        start.ArgumentList.Add("--filter-method");
        start.ArgumentList.Add(typeof(ResourceBudgetPodmanCompositionTests).FullName + "."
            + nameof(ResourceBudgetPodmanCompositionTests.Runs_the_nested_workload_when_launched_by_the_outer_budget_fixture));
        start.ArgumentList.Add("--explicit");
        start.ArgumentList.Add("only");
        start.Environment[MarkerVariable] = marker;
        start.Environment[RoleVariable] = role;
        start.Environment[FailCleanupVariable] = failCleanup ? "1" : "0";
        start.Environment[CleanupBeforeStopVariable] = cleanupBeforeStop ? "1" : "0";
        start.Environment["TMPDIR"] = Path.GetDirectoryName(marker);
        return start;
    }
}
