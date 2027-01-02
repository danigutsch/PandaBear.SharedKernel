using System.Diagnostics;
using SharedKernel.Processes;
using static SharedKernel.DevContainers.ResourceBudgetGuard;

namespace SharedKernel.DevContainers;

/// <summary>Runs one trusted Linux command within resource limits and writes what it measured.</summary>
public static class ResourceBudgetRun
{
    private const int GuardExitCode = 125;
    private const int CancelledExitCode = 130;

    /// <summary>Gets the time that a run with cooperative cleanup may need to end after a cancellation.</summary>
    public static TimeSpan CooperativeCleanupTimeout { get; } = TimeSpan.FromMinutes(3);

    /// <summary>Runs the command and returns its exit code, 125 when a limit stopped it, or 130 when the caller cancelled it.</summary>
    /// <param name="options">The command and its limits.</param>
    /// <param name="ct">Stops the command.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The host is not Linux.</exception>
    /// <exception cref="ArgumentException">A directory is missing, or a path is not absolute.</exception>
    public static async Task<int> Run(ResourceBudgetOptions options, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!OperatingSystem.IsLinux())
        {
            throw new InvalidOperationException("run-with-budget requires Linux.");
        }

        RequireDirectory(options.WorkingDirectory, "--working-directory");
        RequireDirectory(options.ScratchDirectory, "--scratch");
        RequireReportPath(options.ReportPath);
        using var reportStream = new FileStream(options.ReportPath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
        var result = await ResourceBudgetGuard.Run(
            options.Limits,
            () => LinuxResourceBudgetSampler.Measure(options.ScratchDirectory),
            async ct => await Task.Delay(options.SampleInterval, TimeProvider.System, ct).ConfigureAwait(false),
            async ct => await Start(options, ct).ConfigureAwait(false),
            ct).ConfigureAwait(false);
        ResourceBudgetReport.Write(reportStream, result, options.Limits, options.SampleInterval);
        return result.Reason switch
        {
            StopReason.None => result.ExitCode.GetValueOrDefault(),
            StopReason.Cancelled => CancelledExitCode,
            _ => GuardExitCode,
        };
    }

    /// <summary>Runs an isolated Podman engine that removes itself when a surrounding run with cooperative cleanup is stopped.</summary>
    /// <param name="run">Runs the engine. It reports whether the engine was removed through the action, which is <see langword="null"/> without a surrounding run.</param>
    /// <param name="ct">Cancels the engine.</param>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The inherited cooperative cleanup path is invalid.</exception>
    public static async Task<int> Participate(Func<CancellationToken, Action<bool>?, Task<int>> run, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(run);
        return await ResourceBudgetPodmanAbort.RunParticipant(run, ct).ConfigureAwait(false);
    }

    private static async Task<ChildResult> Start(
        ResourceBudgetOptions options, CancellationToken ct)
    {
        string executable;
        try
        {
            executable = PathExecutableResolver.Default.Resolve(options.Command[0]);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            return new ChildResult(null, Started: false);
        }

        var startInfo = new ProcessStartInfo(executable) { WorkingDirectory = options.WorkingDirectory, UseShellExecute = false };
        startInfo.Environment["TMPDIR"] = options.ScratchDirectory;
        foreach (var argument in options.Command.Skip(1))
        {
            startInfo.ArgumentList.Add(argument);
        }

        return await ResourceBudgetProcess.Run(startInfo, options.CooperativePodmanCleanup, ct).ConfigureAwait(false);
    }

    private static void RequireDirectory(string path, string option)
    {
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path))
        {
            throw new ArgumentException($"{option} requires an existing absolute directory.", nameof(path));
        }
    }

    private static void RequireReportPath(string reportPath)
    {
        if (!Path.IsPathFullyQualified(reportPath))
        {
            throw new ArgumentException("--report requires a new absolute file path.", nameof(reportPath));
        }
    }
}
