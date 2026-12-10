using System.Globalization;
using System.Text;
using SharedKernel.InputNormalization;

namespace SharedKernel.DevContainers;

/// <summary>
/// Verifies that a private Podman engine stays quiescent through teardown: no owned process outlives it, and nothing recreates its
/// private paths after they are removed. A process is owned when its environment carries the private engine configuration, which the
/// wrapper gives only to its child and so to everything the child starts, or when its command line names a private engine path, as
/// conmon and its cleanup commands do. Processes of other users and processes that cannot be read are never owned. The only process
/// it signals is the engine's own aardvark-dns daemon, through <see cref="EndDnsServers"/>.
/// </summary>
/// <remarks>
/// The checks sample procfs and the file system, so they cannot see a process that starts and ends between two samples.
/// </remarks>
internal sealed class IsolatedPodmanQuiescence
{
    /// <summary>How long a completed run waits for its owned processes to exit after the engine resources are removed.</summary>
    internal static readonly TimeSpan DefaultOwnedProcessWait = TimeSpan.FromSeconds(30);

    private const int MaximumRecordBytes = 4 * 1024 * 1024;
    private const int MaximumReportedProcesses = 8;
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DnsGrace = TimeSpan.FromSeconds(2);
    private readonly string _procRoot;
    private readonly string[] _environmentEntries;
    private readonly string[] _paths;
    private readonly int _self;
    private readonly TimeProvider _time;

    /// <summary>Creates the check for one private engine.</summary>
    /// <param name="procRoot">The process filesystem root.</param>
    /// <param name="environmentEntries">Exact <c>NAME=value</c> entries that only owned processes inherit.</param>
    /// <param name="paths">The private engine roots; they are removed before <see cref="VerifyRemoved"/> runs.</param>
    /// <param name="time">The clock the waits use, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
    internal IsolatedPodmanQuiescence(string procRoot, IEnumerable<string> environmentEntries, IEnumerable<string> paths, TimeProvider? time = null)
    {
        _procRoot = procRoot;
        _time = time ?? TimeProvider.System;
        _environmentEntries = [.. environmentEntries];
        _paths = [.. paths.Select(Path.TrimEndingDirectorySeparator)];
        _self = Environment.ProcessId;
    }

    /// <summary>Waits until no owned process runs.</summary>
    /// <param name="wait">How long to wait.</param>
    /// <param name="ct">Cancels the wait, such as at the cleanup deadline.</param>
    /// <exception cref="InvalidOperationException">
    /// An owned process still runs when the wait ends, and the message names each one, or the process filesystem could not be listed.
    /// </exception>
    internal async Task WaitForOwnedExit(TimeSpan wait, CancellationToken ct)
    {
        var deadline = _time.GetUtcNow() + wait;
        while (true)
        {
            var owned = FindOwned();
            if (owned.Count == 0)
            {
                return;
            }

            if (_time.GetUtcNow() >= deadline)
            {
                throw new InvalidOperationException($"Owned processes still run after the private engine teardown: {Describe(owned)}.");
            }

            await Task.Delay(Interval, _time, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Checks for a short settling time that the removed private paths stay removed and no owned process appears.</summary>
    /// <param name="ct">Cancels the check, such as at the cleanup deadline.</param>
    /// <exception cref="InvalidOperationException">
    /// A private path was recreated, an owned process runs, or the process filesystem could not be listed.
    /// </exception>
    internal async Task VerifyRemoved(CancellationToken ct)
    {
        var deadline = _time.GetUtcNow() + Settle;
        while (true)
        {
            if (_paths.Any(Path.Exists))
            {
                throw new InvalidOperationException("The private engine paths were recreated after removal.");
            }

            var owned = FindOwned();
            if (owned.Count != 0)
            {
                throw new InvalidOperationException($"Owned processes run after the private engine was removed: {Describe(owned)}.");
            }

            if (_time.GetUtcNow() >= deadline)
            {
                return;
            }

            await Task.Delay(Interval, _time, ct).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Ends this engine's own aardvark-dns daemon when it outlives container teardown. Netavark removes a container's DNS entries and
    /// sends SIGHUP when the container leaves its network, and aardvark-dns exits by itself when a reload finds no configuration, so the
    /// daemon first gets a short grace to do that. A daemon that is still running gets the same SIGHUP when its configuration directory
    /// holds nothing but its PID file, and SIGTERM after that. Only daemons of the current user whose <c>--config</c> is this engine's
    /// DNS directory are signalled, and only while their process start time is unchanged.
    /// </summary>
    /// <param name="runRoot">The private engine's run root, whose <c>networks/aardvark-dns</c> directory the daemon uses.</param>
    /// <param name="signal">Sends a signal (<c>HUP</c> or <c>TERM</c>) to a process and reports whether it was sent.</param>
    /// <param name="ct">Cancels the wait, such as at the cleanup deadline.</param>
    /// <returns>A diagnostic line that says what ended the daemon or that it still runs, or <see langword="null"/> when none outlived teardown.</returns>
    internal async Task<string?> EndDnsServers(string runRoot, Func<string, int, CancellationToken, Task<bool>> signal, CancellationToken ct)
    {
        var daemons = await WaitForDnsExit(runRoot, ct).ConfigureAwait(false);
        if (daemons.Count == 0)
        {
            return null;
        }

        var pids = string.Join(' ', daemons.Keys.Select(static pid => pid.ToString(CultureInfo.InvariantCulture)));
        var directory = Path.Combine(runRoot, "networks", "aardvark-dns");
        if (HoldsOnlyPidFile(directory))
        {
            await Signal(runRoot, daemons, "HUP", signal, ct).ConfigureAwait(false);
            daemons = await WaitForDnsExit(runRoot, ct).ConfigureAwait(false);
            if (daemons.Count == 0)
            {
                return $"The private aardvark-dns PID(s) {pids} outlived container teardown; a reload of the empty configuration ended them.";
            }
        }

        await Signal(runRoot, daemons, "TERM", signal, ct).ConfigureAwait(false);
        daemons = await WaitForDnsExit(runRoot, ct).ConfigureAwait(false);
        return daemons.Count == 0
            ? $"The private aardvark-dns PID(s) {pids} outlived container teardown; SIGTERM ended them."
            : $"The private aardvark-dns PID(s) {pids} outlived container teardown and still run after SIGTERM.";
    }

    /// <summary>Lists the live processes that belong to the private engine, except the wrapper itself.</summary>
    /// <returns>Each owned process identifier and command name, in ascending identifier order.</returns>
    /// <exception cref="InvalidOperationException">The process filesystem could not be listed.</exception>
    internal IReadOnlyList<(int Pid, string Name)> FindOwned()
    {
        List<(int Pid, string Name)> owned = [];
        IEnumerable<string> entries;
        try
        {
            entries = Directory.EnumerateDirectories(_procRoot);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException("The owned processes of the private engine could not be listed.", exception);
        }

        foreach (var entry in entries)
        {
            if (!int.TryParse(Path.GetFileName(entry), NumberStyles.None, CultureInfo.InvariantCulture, out var pid) || pid <= 0 || pid == _self)
            {
                continue;
            }

            var environment = ReadRecord(Path.Combine(entry, "environ"));
            var arguments = ReadRecord(Path.Combine(entry, "cmdline"));
            if (environment.Any(_environmentEntries.Contains) || arguments.Any(NamesPrivatePath))
            {
                owned.Add((pid, ReadName(entry)));
            }
        }

        return [.. owned.OrderBy(static process => process.Pid)];
    }

    private static SortedDictionary<int, ulong> FindDnsServers(string runRoot, string procRoot)
    {
        try
        {
            return PodmanDnsPreflight.FindRunRootDaemons(procRoot, runRoot);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // A daemon that exits while it is read leaves a partial record; the next sample decides.
            return [];
        }
    }

    private static bool HoldsOnlyPidFile(string directory)
    {
        try
        {
            return Directory.EnumerateFileSystemEntries(directory).All(static entry => Path.GetFileName(entry) == "aardvark.pid");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private async Task<SortedDictionary<int, ulong>> WaitForDnsExit(string runRoot, CancellationToken ct)
    {
        var deadline = _time.GetUtcNow() + DnsGrace;
        while (true)
        {
            var daemons = FindDnsServers(runRoot, _procRoot);
            if (daemons.Count == 0 || _time.GetUtcNow() >= deadline)
            {
                return daemons;
            }

            await Task.Delay(Interval, _time, ct).ConfigureAwait(false);
        }
    }

    private async Task Signal(
        string runRoot, SortedDictionary<int, ulong> daemons, string name, Func<string, int, CancellationToken, Task<bool>> signal,
        CancellationToken ct)
    {
        foreach (var (pid, startTime) in daemons)
        {
            // The identity is read again right before the signal, so a reused process ID never receives it.
            if (FindDnsServers(runRoot, _procRoot).TryGetValue(pid, out var current) && current == startTime)
            {
                _ = await signal(name, pid, ct).ConfigureAwait(false);
            }
        }
    }


    private static string Describe(IReadOnlyList<(int Pid, string Name)> owned)
    {
        var listed = owned.Take(MaximumReportedProcesses)
            .Select(static process => string.Create(CultureInfo.InvariantCulture, $"{process.Pid} ({ControlCharacters.Escape(process.Name)})"));
        var more = owned.Count > MaximumReportedProcesses
            ? string.Create(CultureInfo.InvariantCulture, $" and {owned.Count - MaximumReportedProcesses} more")
            : string.Empty;
        return string.Join(", ", listed) + more;
    }

    private static string[] ReadRecord(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, bufferSize: 1);
            using var content = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int read;
            while (content.Length < MaximumRecordBytes && (read = stream.Read(chunk)) > 0)
            {
                content.Write(chunk, 0, (int)Math.Min(read, MaximumRecordBytes - content.Length));
            }

            return Encoding.UTF8.GetString(content.GetBuffer(), 0, (int)content.Length).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The process exited, or it belongs to another user and so cannot inherit the private engine.
            return [];
        }
    }

    private static string ReadName(string process)
    {
        try
        {
            return File.ReadAllText(Path.Combine(process, "comm")).TrimEnd('\n');
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "exited";
        }
    }

    private bool NamesPrivatePath(string argument)
    {
        foreach (var path in _paths)
        {
            for (var index = argument.IndexOf(path, StringComparison.Ordinal); index >= 0;
                index = argument.IndexOf(path, index + 1, StringComparison.Ordinal))
            {
                var end = index + path.Length;
                if (end == argument.Length || argument[end] == Path.DirectorySeparatorChar)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
