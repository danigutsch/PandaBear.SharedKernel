using System.Diagnostics;
using System.Globalization;
using SharedKernel.IO;
using SharedKernel.Processes;
using static SharedKernel.RepoConfig.Tool.ResourceBudgetGuard;

namespace SharedKernel.RepoConfig.Tool;

/// <summary>Runs the literal command and observes its Linux process tree when stopped.</summary>
internal static class ResourceBudgetProcess
{
    private const int NoSuchProcess = 3;
    private const int ObservationLimit = 4096;
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(2);

    /// <summary>Returns the natural exit or stops and verifies the observed owned tree after cancellation.</summary>
    public static async Task<ChildResult> Run(ProcessStartInfo startInfo, CancellationToken ct) =>
        await Run(startInfo, cooperativePodmanCleanup: false, ct).ConfigureAwait(false);

    /// <summary>Optionally lets the verified nested Podman command complete its own bounded teardown.</summary>
    public static async Task<ChildResult> Run(ProcessStartInfo startInfo, bool cooperativePodmanCleanup, CancellationToken ct) =>
        await Run(startInfo, cooperativePodmanCleanup, TimeProvider.System, ct).ConfigureAwait(false);

    /// <summary>Runs the child as above, timing the teardown and the exit verification with the supplied clock.</summary>
    public static async Task<ChildResult> Run(
        ProcessStartInfo startInfo, bool cooperativePodmanCleanup, TimeProvider timeProvider, CancellationToken ct)
    {
        if (ct.IsCancellationRequested)
        {
            return new ChildResult(null, Started: false);
        }

        ResourceBudgetPodmanAbort? podman = null;
        Process process;
        try
        {
            podman = cooperativePodmanCleanup ? ResourceBudgetPodmanAbort.Create(startInfo) : null;
            process = ProcessTree.Start(startInfo);
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            podman?.Dispose();
            return new ChildResult(null, Started: false);
        }

        using (podman)
        using (process)
        {
            var root = ReadProcess(process.Id, out _);
            try
            {
                await process.WaitForExitAsync(ct).ConfigureAwait(false);
                return new ChildResult(process.ExitCode);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                var observed = Capture(root, ReadProc, exitedRootIsObserved: false);
                var podmanTeardown = podman is null ? (ResourceBudgetPodmanAbort.Outcome?)null
                    : await podman.RequestStop(process, timeProvider).ConfigureAwait(false);
                if (podman is not null && !process.HasExited)
                {
                    observed = ObserveAfterStop(observed, root, ReadProc);
                }

                await ProcessTree.Terminate(process, ExitTimeout).ConfigureAwait(false);
                var cleanup = await Verify(observed, timeProvider).ConfigureAwait(false);
                return new ChildResult(null, cleanup with { PodmanTeardown = podmanTeardown });
            }
        }
    }

    /// <summary>Reads a procfs entry and reports whether the read established its contents or absence.</summary>
    /// <param name="file">An absolute path to a procfs entry.</param>
    /// <param name="readable">Whether the read established the entry contents or its absence.</param>
    /// <returns>The entry contents, or <see langword="null"/> if unavailable.</returns>
    internal delegate string? ProcReader(string file, out bool readable);

    /// <summary>Adds the tree observed after cooperative teardown, while <see cref="Process.HasExited"/> is still false.</summary>
    /// <remarks>
    /// <see cref="Process.HasExited"/> can lag procfs. A root whose stat entry is absent, shows a zombie or dead state,
    /// or shows another start time for a reused pid has exited. The stop-time observation then stands, as after a confirmed exit.
    /// </remarks>
    /// <param name="observed">The tree observed when the stop began.</param>
    /// <param name="root">The owned root identity recorded at launch.</param>
    /// <param name="read">Reads procfs entries.</param>
    /// <returns>The combined observation.</returns>
    public static Observation ObserveAfterStop(Observation observed, ProcessIdentity? root, ProcReader read)
    {
        var latest = Capture(root, read, exitedRootIsObserved: true);
        return new Observation([.. observed.Identities.Union(latest.Identities)], observed.Complete && latest.Complete);
    }

    private static Observation Capture(ProcessIdentity? root, ProcReader read, bool exitedRootIsObserved)
    {
        if (root is not { } expected)
        {
            return new Observation([], false);
        }

        if (ReadProcess(expected.Id, read, out var rootReadable) != expected)
        {
            // WHY: A readable entry establishes that the root exited; a failed read establishes nothing.
            return new Observation([], exitedRootIsObserved && rootReadable);
        }

        List<ProcessIdentity> identities = [expected];
        HashSet<int> seen = [expected.Id];
        var threadCount = 0;
        var complete = true;
        for (var index = 0; index < identities.Count; index++)
        {
            var taskDirectory = ProcPath(identities[index].Id) + "/task";
            try
            {
                foreach (var thread in Directory.EnumerateDirectories(taskDirectory))
                {
                    if (++threadCount > ObservationLimit)
                    {
                        return new Observation(identities, false);
                    }

                    var children = read(thread + "/children", out var readable);
                    complete &= readable && (children is not null || !Directory.Exists(thread));
                    foreach (var child in children?.Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries) ?? [])
                    {
                        if (!int.TryParse(child, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0)
                        {
                            complete = false;
                            continue;
                        }

                        if (!seen.Add(id))
                        {
                            continue;
                        }

                        if (seen.Count > ObservationLimit)
                        {
                            return new Observation(identities, false);
                        }

                        var identity = ReadProcess(id, read, out var valid);
                        complete &= valid;
                        if (identity is { } running)
                        {
                            identities.Add(running);
                        }
                    }
                }
            }
            catch (DirectoryNotFoundException)
            {
                // The process exited during observation.
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                complete = false;
            }
        }

        return new Observation(identities, complete);
    }

    private static async Task<Cleanup> Verify(Observation observed, TimeProvider timeProvider)
    {
        var complete = observed.Complete;
        var started = timeProvider.GetTimestamp();
        int remaining;
        do
        {
            remaining = 0;
            foreach (var identity in observed.Identities)
            {
                if (ReadProcess(identity.Id, out var valid) == identity)
                {
                    remaining++;
                }

                complete &= valid;
            }

            if (remaining == 0 || timeProvider.GetElapsedTime(started) >= ExitTimeout)
            {
                break;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(50), timeProvider).ConfigureAwait(false);
        }
        while (true);

        return new Cleanup(complete, observed.Identities.Count, remaining);
    }

    private static ProcessIdentity? ReadProcess(int id, out bool readable) => ReadProcess(id, ReadProc, out readable);

    private static ProcessIdentity? ReadProcess(int id, ProcReader read, out bool readable)
    {
        var stat = read(ProcPath(id) + "/stat", out readable);
        if (stat is null)
        {
            return null;
        }

        var closingParenthesis = stat.LastIndexOf(')', StringComparison.Ordinal);
        var fields = stat[(closingParenthesis + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        ulong startTicks = 0;
        readable = closingParenthesis >= 0 && fields.Length > 19
            && ulong.TryParse(fields[19], NumberStyles.None, CultureInfo.InvariantCulture, out startTicks);
        if (!readable || fields[0] is "Z" or "X")
        {
            return null;
        }

        return new ProcessIdentity(id, startTicks);
    }

    /// <summary>Reads a procfs entry and distinguishes absence from an observation failure.</summary>
    /// <param name="file">An absolute path to a procfs entry.</param>
    /// <param name="readable">Whether the read established the entry contents or its absence.</param>
    /// <returns>The entry contents, or <see langword="null"/> if unavailable.</returns>
    public static string? ReadProc(string file, out bool readable)
    {
        readable = true;
        try
        {
            return BoundedReader.ReadAllText(file, BoundedReader.TextFileLimit);
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (IOException exception) when (exception.HResult == NoSuchProcess)
        {
            // WHY: Linux procfs returns ESRCH when the process exits after the file opens.
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            readable = false;
            return null;
        }
    }

    private static string ProcPath(int id) => "/proc/" + id.ToString(CultureInfo.InvariantCulture);

    /// <summary>Identifies one process instance by its pid and kernel start time.</summary>
    /// <param name="Id">The process id.</param>
    /// <param name="StartTicks">The start time in clock ticks after boot.</param>
    internal sealed record ProcessIdentity(int Id, ulong StartTicks);

    /// <summary>Lists the observed process identities and whether the observation was complete.</summary>
    /// <param name="Identities">The observed process identities.</param>
    /// <param name="Complete">Whether every procfs read established its contents or absence.</param>
    internal sealed record Observation(IReadOnlyList<ProcessIdentity> Identities, bool Complete);
}
