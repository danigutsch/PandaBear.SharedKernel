using System.CommandLine;
using System.CommandLine.Parsing;
using System.Diagnostics;
using System.Globalization;
using SharedKernel.DevContainers;
using SharedKernel.Processes;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>The <c>run-isolated-podman</c> command.</summary>
internal sealed class IsolatedPodmanCommand
{
    /// <summary>The name of the command, which needs time to clean up its private engine after a shutdown signal.</summary>
    public const string Name = "run-isolated-podman";

    private const int MaxTimeoutSeconds = 4_294_967;

    private readonly Option<string> _imageStore = new("--image-store")
    {
        Description = "Absolute path to an existing read-only additional overlay image store.",
        HelpName = "directory",
        Required = true,
    };

    private readonly Option<int> _timeout = new("--timeout-seconds")
    {
        Description = "Maximum duration of the test command, in seconds.",
        DefaultValueFactory = _ => 1_800,
    };

    private readonly Option<string> _networkHelper = new("--network-helper")
    {
        Description = "Installed rootless network helper. Defaults to pasta.",
        DefaultValueFactory = _ => "pasta",
    };

    private readonly Option<string?> _runtimeParent = new("--runtime-parent")
    {
        Description = "Existing absolute directory for private transient engine state. The graph and volumes stay under TMPDIR.",
        HelpName = "directory",
    };

    private readonly Option<string?> _cgroupParentSlice = new("--cgroup-parent-slice")
    {
        Description = "Active user systemd slice that contains the launcher and the private Podman workloads it observes.",
        HelpName = "slice",
    };

    private readonly Option<string?> _logDirectory = new("--log-directory")
    {
        Description = "Existing absolute directory for new stdout.log and stderr.log files.",
        HelpName = "directory",
    };

    private readonly Option<long> _maxLogBytes = new("--max-log-bytes")
    {
        Description = "Maximum bytes written to each child log. Required with --log-directory.",
    };

    private readonly Argument<string[]> _child = new("command")
    {
        Arity = ArgumentArity.OneOrMore,
        Description = "Trusted test executable and arguments. Put '--' before the executable to forward its options.",
    };

    private readonly RepoConfigToolEnvironment _environment;

    private IsolatedPodmanCommand(RepoConfigToolEnvironment environment)
    {
        _environment = environment;
        _networkHelper.AcceptOnlyFromAmong("pasta", "slirp4netns");
        _timeout.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<int>() is <= 0 or > MaxTimeoutSeconds)
            {
                result.AddError($"--timeout-seconds must be between 1 and {MaxTimeoutSeconds.ToString(CultureInfo.InvariantCulture)}.");
            }
        });
        _cgroupParentSlice.Validators.Add(static result =>
        {
            var slice = result.GetValueOrDefault<string?>();
            if (slice is not null && (!slice.EndsWith(".slice", StringComparison.Ordinal) || slice.AsSpan().IndexOfAny('/', '\\') >= 0))
            {
                result.AddError("--cgroup-parent-slice must name a user systemd slice.");
            }
        });
        _maxLogBytes.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<long>() <= 0)
            {
                result.AddError("--max-log-bytes must be a positive whole number.");
            }
        });
    }

    /// <summary>Creates the command.</summary>
    public static Command Create(RepoConfigToolEnvironment environment)
    {
        var options = new IsolatedPodmanCommand(environment);
        Command command = new(Name, "Run a test command with its own local rootless Podman engine.")
        {
            options._imageStore, options._timeout, options._networkHelper, options._runtimeParent, options._cgroupParentSlice, options._logDirectory,
            options._maxLogBytes, options._child,
        };
        command.Validators.Add(options.RequireBothLogOptions);
        RepoConfigCommandLine.SetGuardedAction(command, options.Run);
        return command;
    }

    private void RequireBothLogOptions(CommandResult result)
    {
        if ((result.GetResult(_logDirectory) is null) != (result.GetResult(_maxLogBytes) is null))
        {
            result.AddError("--log-directory and --max-log-bytes must be supplied together.");
        }
    }

    private async Task<int> Run(ParseResult parseResult, TextWriter output, TextWriter error, CancellationToken ct)
    {
        var duration = TimeSpan.FromSeconds(parseResult.GetRequiredValue(_timeout));
        var startInfo = Child(parseResult);
        if (parseResult.GetValue(_logDirectory) is not { } directory)
        {
            return await RunWith(_environment.IsolatedPodmanCommandRunner ?? new BoundedProcessRunner(duration)).ConfigureAwait(false);
        }

        ct.ThrowIfCancellationRequested();
        var logPath = PodmanFileLogRunner.ResolveDirectory(directory);
        using var stdout = PodmanFileLogRunner.OpenLog(Path.Combine(logPath, "stdout.log"));
        using var stderr = PodmanFileLogRunner.OpenLog(Path.Combine(logPath, "stderr.log"));
        return await RunWith(new PodmanFileLogRunner(duration, stdout, stderr, parseResult.GetRequiredValue(_maxLogBytes))).ConfigureAwait(false);

        async Task<int> RunWith(IProcessRunner runner) => await ResourceBudgetPodmanAbort.RunParticipant(
            async (ct, reportTeardown) => await IsolatedPodman.Run(
                _environment.PodmanHost ?? PodmanDnsHost.Current(),
                parseResult.GetRequiredValue(_imageStore),
                parseResult.GetRequiredValue(_networkHelper),
                parseResult.GetValue(_runtimeParent),
                parseResult.GetValue(_cgroupParentSlice),
                startInfo,
                runner,
                output,
                error,
                reportTeardown,
                _environment.IsolatedPodmanOwnedProcessWait,
                ct).ConfigureAwait(false),
            ct).ConfigureAwait(false);
    }

    private ProcessStartInfo Child(ParseResult parseResult)
    {
        var arguments = parseResult.GetRequiredValue(_child);
        return new ProcessStartInfo(PathExecutableResolver.Default.Resolve(arguments[0]), arguments.Skip(1)) { WorkingDirectory = _environment.WorkingDirectory };
    }
}
