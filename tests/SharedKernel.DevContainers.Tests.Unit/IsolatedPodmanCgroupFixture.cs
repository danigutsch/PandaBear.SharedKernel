using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.DevContainers.Tests.Unit;

/// <summary>Supplies cgroup files and private Podman observations without launching processes.</summary>
internal sealed class IsolatedPodmanCgroupFixture : IProcessRunner
{
    /// <summary>The selected user slice unit.</summary>
    public const string Slice = "budget.slice";

    /// <summary>The physical cgroup reported for the selected slice.</summary>
    public const string Parent = "/fixture/budget.slice";

    /// <summary>The expected launcher membership under the slice.</summary>
    public const string Launcher = Parent + "/launcher.scope";
    private const string Payload = Parent + "/libpod.scope/container";
    private const string Proc = "/fixture/proc";
    private const string Container = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private readonly TaskCompletionSource<ProcessOutput> _child = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly List<(string FileName, string[] Arguments)> _managerCommands = [];
    private Task<ProcessOutput>? _runningChild;

    /// <summary>The resolved executable supplied to the synthetic systemd manager.</summary>
    public string? SystemctlExecutable { get; set; } = Path.Combine(Path.GetTempPath(), "systemctl-fixture");

    /// <summary>Overrides the user manager response for slice resolution failure tests.</summary>
    public PodmanCommandResult? ManagerResult { get; set; }

    /// <summary>An optional failure when reading the launcher's membership.</summary>
    public Exception? LauncherReadFailure { get; set; }

    /// <summary>The launcher membership reported by the fixture.</summary>
    public string LauncherCgroup { get; set; } = Launcher;

    /// <summary>The payload membership reported by the fixture.</summary>
    public string PayloadCgroup { get; set; } = Payload;

    /// <summary>The slice's original memory limit.</summary>
    public string? MaximumMemory { get; set; } = "16384";

    /// <summary>The slice's swap limit.</summary>
    public string? MaximumSwap { get; set; } = "0";

    /// <summary>An optional memory limit reported after the child launches.</summary>
    public string? MemoryAfterLaunch { get; set; }

    /// <summary>An optional slice memory limit reported as soon as the child starts, before the first inspection.</summary>
    public string? MemoryAtChildStart { get; set; }

    /// <summary>The effective leaf controls reported independently for both process scopes.</summary>
    public (string Memory, string Swap) MemberLimits { get; set; } = ("max", "max");

    /// <summary>Whether the child returns during the second inspection.</summary>
    public bool CompleteChildOnConfirmation { get; set; }

    /// <summary>Whether the second inspection sees a new start time with the same process IDs.</summary>
    public bool RestartOnConfirmation { get; set; }

    /// <summary>An optional unexpected inventory failure after the owned child starts.</summary>
    public FormatException? InventoryFailure { get; set; }

    /// <summary>Supplies exceptional private responses, with the current container inspection count.</summary>
    public Func<string[], int, PodmanCommandResult?>? QueryOverride { get; set; }

    /// <summary>Completes the child synchronously with the supplied status.</summary>
    public int? ImmediateExitCode { get; set; }

    /// <summary>The number of container inspections made through the private engine.</summary>
    public int InspectionCount { get; private set; }

    /// <summary>The number of private configuration checks before observations.</summary>
    public int VerifiedFiles { get; private set; }

    /// <summary>The number of user systemd manager queries.</summary>
    public int ManagerQueries { get; private set; }

    /// <summary>The token passed to the owned child.</summary>
    public CancellationToken ChildToken { get; private set; }

    /// <summary>Whether the task returned to the wrapper has finished.</summary>
    public bool ChildCompleted => _runningChild?.IsCompleted == true;

    /// <summary>The fixture command observed by the process runner.</summary>
    public ProcessStartInfo Command { get; } = new(Path.Combine(Path.GetTempPath(), "isolated-child-fixture"));

    /// <summary>Resolves the slice through the synthetic systemd and cgroup readers.</summary>
    public async Task<IsolatedPodmanCgroupBudget> Resolve(CancellationToken ct, string slice = Slice) =>
        await IsolatedPodmanCgroupBudget.Resolve(new PodmanDnsHost(null, null, Proc, true, Systemd), slice, SystemctlExecutable, Read, ct);

    /// <summary>Runs the fixture child under <paramref name="budget"/>, observing the private engine through the fixture.</summary>
    public async Task<ProcessOutput> RunUnder(IsolatedPodmanCgroupBudget budget, TextWriter error, CancellationToken ct) =>
        await budget.Run(Command, this, VerifyFiles, Query, error, ct);

    /// <summary>Asserts that every user manager query asked <c>systemctl</c> to show the properties of the selected slice.</summary>
    public void ShouldHaveShownTheSliceThroughTheUserManager()
    {
        _managerCommands.ShouldNotBeEmpty();
        foreach (var (fileName, arguments) in _managerCommands)
        {
            fileName.ShouldBe(SystemctlExecutable);
            arguments.ShouldBe(ExpectedManagerArguments);
        }
    }

    /// <summary>Records each configuration check requested by the wrapper.</summary>
    public void VerifyFiles() => VerifiedFiles++;

    /// <summary>Answers one private engine inspection.</summary>
    /// <exception cref="InvalidOperationException">The fixture received an unexpected query.</exception>
    /// <exception cref="FormatException">The fixture injected an unexpected inventory failure.</exception>
    public Task<PodmanCommandResult> Query(string[] arguments, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (arguments[0] == "container")
        {
            InspectionCount++;
        }
        if (QueryOverride?.Invoke(arguments, InspectionCount) is { } result)
        {
            return Task.FromResult(result);
        }

        var response = arguments[0] switch
        {
            "info" => "systemd\n",
            "ps" when ChildToken.CanBeCanceled && InventoryFailure is { } failure => throw failure,
            "ps" => Container + "\n",
            "container" => Inspect(arguments[3]),
            _ => throw new InvalidOperationException("Unexpected private Podman query."),
        };
        return Task.FromResult(new PodmanCommandResult(0, response, string.Empty));
    }

    /// <inheritdoc />
    public Task<ProcessOutput> Run(ProcessStartInfo startInfo, TextWriter? forward, CancellationToken cancellationToken)
    {
        ChildToken = cancellationToken;
        _runningChild = ImmediateExitCode is { } exitCode
            ? Task.FromResult(new ProcessOutput(exitCode, "preserved output")) : _child.Task.WaitAsync(cancellationToken);
        return _runningChild;
    }

    /// <summary>Releases the fixture's child even when the wrapper did not cancel it.</summary>
    public Task ReleaseChild()
    {
        _child.TrySetResult(new ProcessOutput(0, "fixture released"));
        return _runningChild is { } running ? running : Task.CompletedTask;
    }

    private static string[] ExpectedManagerArguments => ["--user", "show", "--property=Id,LoadState,ActiveState,ControlGroup", "--", Slice];

    private bool IsExpectedManagerCommand(string fileName, IEnumerable<string> arguments) =>
        fileName == SystemctlExecutable && arguments.SequenceEqual(ExpectedManagerArguments);

    private Task<PodmanCommandResult> Systemd(ProcessStartInfo startInfo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ManagerQueries++;
        _managerCommands.Add((startInfo.FileName, [.. startInfo.ArgumentList]));
        if (!IsExpectedManagerCommand(startInfo.FileName, startInfo.ArgumentList))
        {
            throw new InvalidOperationException($"Unexpected systemctl invocation: {startInfo.FileName} {string.Join(' ', startInfo.ArgumentList)}");
        }

        return Task.FromResult(ManagerResult ?? new PodmanCommandResult(0,
            $"Id={Slice}\nLoadState=loaded\nActiveState=active\nControlGroup={Parent}\n", string.Empty));
    }

    private string Inspect(string format)
    {
        if (InspectionCount == 2 && CompleteChildOnConfirmation)
        {
            _child.SetResult(new ProcessOutput(0, "preserved output"));
        }

        var started = InspectionCount > 1 && RestartOnConfirmation ? "2026-11-26T12:00:01Z" : "2026-11-26T12:00:00Z";
        return string.Join('\t', format.Split('\t').Select(field => field switch
        {
            "{{.ID}}" => Container,
            "{{.State.Running}}" => "true",
            "{{.State.Paused}}" => "false",
            "{{.State.Pid}}" => "1001",
            "{{.State.ConmonPid}}" => "1002",
            "{{.State.StartedAt}}" => started,
            _ => throw new InvalidOperationException("Unexpected private Podman inspection field."),
        })) + "\n";
    }

    private string? Read(string file)
    {
        file = file.Replace('\\', '/');
        return file switch
        {
            Proc + "/self/mountinfo" => "35 29 0:28 / /sys/fs/cgroup rw,nosuid,nodev,noexec,relatime - cgroup2 cgroup rw\n",
            Proc + "/self/cgroup" when LauncherReadFailure is { } failure => throw failure,
            Proc + "/self/cgroup" => "0::" + LauncherCgroup,
            Proc + "/1001/stat" => "1001 (payload) S " + string.Concat(Enumerable.Repeat("0 ", 18)) + "55",
            Proc + "/1001/cgroup" => "0::" + PayloadCgroup,
            Proc + "/1002/stat" => "1002 (conmon) S " + string.Concat(Enumerable.Repeat("0 ", 18)) + "56",
            Proc + "/1002/cgroup" => "0::" + Launcher,
            "/sys/fs/cgroup" + Parent + "/memory.max" =>
                (ChildToken.CanBeCanceled ? MemoryAtChildStart : null)
                ?? (InspectionCount > 0 ? MemoryAfterLaunch : null)
                ?? MaximumMemory,
            "/sys/fs/cgroup" + Parent + "/memory.swap.max" => MaximumSwap,
            "/sys/fs/cgroup" + Payload + "/memory.max" or "/sys/fs/cgroup" + Launcher + "/memory.max" => MemberLimits.Memory,
            "/sys/fs/cgroup" + Payload + "/memory.swap.max" or "/sys/fs/cgroup" + Launcher + "/memory.swap.max" => MemberLimits.Swap,
            _ when file.StartsWith("/sys/fs/cgroup/", StringComparison.Ordinal) => "max",
            _ => null,
        };
    }
}
