using System.CommandLine;
using SharedKernel.DevContainers;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>The <c>run-with-budget</c> command.</summary>
internal sealed class ResourceBudgetCommandLine
{
    /// <summary>The Linux subcommand that needs time to verify owned process shutdown after a signal.</summary>
    public const string Name = "run-with-budget";

    /// <summary>Names the option that lets nested isolated Podman commands clean up.</summary>
    public const string CleanupOptionName = "--cooperative-podman-cleanup";

    private const long BytesPerMiB = 1024 * 1024;
    private const int MaxDelaySeconds = 4_294_967;

    private readonly Option<string> _workingDirectory = new("--working-directory")
    {
        Description = "Existing absolute working directory for the trusted command.",
        Required = true,
    };

    private readonly Option<string> _scratch = new("--scratch")
    {
        Description = "Existing absolute scratch directory to measure and set as child TMPDIR.",
        Required = true,
    };

    private readonly Option<string> _report = new("--report")
    {
        Description = "New absolute file path for the bounded JSON report.",
        Required = true,
    };

    private readonly Option<long> _hostMemory = new("--minimum-host-memory-mib")
    {
        Description = "Minimum Linux host MemAvailable in MiB.",
        Required = true,
    };

    private readonly Option<long> _cgroup = new("--minimum-cgroup-headroom-mib")
    {
        Description = "Optional minimum remaining headroom in MiB under a finite inherited cgroup-v2 cap.",
    };

    private readonly Option<long> _scratchSpace = new("--minimum-scratch-mib")
    {
        Description = "Minimum available space in the scratch filesystem in MiB.",
        Required = true,
    };

    private readonly Option<int> _interval = new("--sample-seconds")
    {
        Description = "Seconds between samples while the command is running.",
        Required = true,
    };

    private readonly Option<decimal> _pressure = ResourceBudgetInputs.MemoryPressure();

    private readonly Option<int> _streak = new("--pressure-samples")
    {
        Description = "Consecutive samples above the pressure maximum needed to stop. Defaults to 2.",
        DefaultValueFactory = static _ => 2,
    };

    private readonly Option<bool> _rejectMemoryFilesystem = new("--reject-memory-filesystem")
    {
        Description = "Reject tmpfs and ramfs for scratch and require a recognized filesystem type.",
    };

    private readonly Option<bool> _cooperativePodmanCleanup = new(CleanupOptionName)
    {
        Description = "Allow nested run-isolated-podman commands to retire their verified private engines before forced shutdown.",
    };

    private readonly Argument<string[]> _child = ResourceBudgetInputs.ChildCommand();

    private ResourceBudgetCommandLine()
    {
        ValidateMiB(_hostMemory);
        ValidateMiB(_cgroup);
        ValidateMiB(_scratchSpace);
        _interval.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() is <= 0 or > MaxDelaySeconds)
            {
                result.AddError("--sample-seconds must be between 1 and 4294967.");
            }
        });
        _streak.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<int>() < 2)
            {
                result.AddError("--pressure-samples must be at least 2.");
            }
        });
    }

    /// <summary>Creates the Linux budget subcommand.</summary>
    public static Command Create()
    {
        ResourceBudgetCommandLine inputs = new();
        Command command = new(Name, "Run one trusted Linux command within caller-supplied resource floors.")
        {
            inputs._workingDirectory,
            inputs._scratch,
            inputs._report,
            inputs._hostMemory,
            inputs._cgroup,
            inputs._scratchSpace,
            inputs._interval,
            inputs._pressure,
            inputs._streak,
            inputs._rejectMemoryFilesystem,
            inputs._cooperativePodmanCleanup,
            inputs._child,
        };
        CommandExecution.SetGuardedAction(command, async (parseResult, _, _, ct) =>
            await ResourceBudgetRun.Run(inputs.Options(parseResult), ct).ConfigureAwait(false));
        return command;
    }

    private ResourceBudgetOptions Options(ParseResult parseResult)
    {
        var limits = new ResourceBudgetLimits(
            parseResult.GetRequiredValue(_hostMemory) * BytesPerMiB,
            parseResult.GetRequiredValue(_scratchSpace) * BytesPerMiB,
            parseResult.GetResult(_cgroup) is null ? null : parseResult.GetValue(_cgroup) * BytesPerMiB)
        {
            MaximumMemoryPressurePercent = parseResult.GetResult(_pressure) is null ? null : parseResult.GetValue(_pressure),
            ConsecutivePressureSamples = parseResult.GetValue(_streak),
            RejectMemoryBackedScratch = parseResult.GetValue(_rejectMemoryFilesystem),
        };
        return new ResourceBudgetOptions(
            parseResult.GetRequiredValue(_workingDirectory),
            parseResult.GetRequiredValue(_scratch),
            parseResult.GetRequiredValue(_report),
            limits,
            TimeSpan.FromSeconds(parseResult.GetRequiredValue(_interval)),
            parseResult.GetRequiredValue(_child))
        {
            CooperativePodmanCleanup = parseResult.GetValue(_cooperativePodmanCleanup),
        };
    }

    private static void ValidateMiB(Option<long> option) =>
        option.Validators.Add(result =>
        {
            if (result.GetValueOrDefault<long>() is <= 0 or > long.MaxValue / BytesPerMiB)
            {
                result.AddError($"{option.Name} requires a positive whole MiB value that fits in a byte count.");
            }
        });
}
