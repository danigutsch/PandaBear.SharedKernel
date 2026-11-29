using System.Globalization;
using System.Text;
using SharedKernel.InputNormalization;

namespace SharedKernel.DevContainers;

/// <summary>
/// Verifies that a private Podman engine stays quiescent through teardown: no owned process outlives it, and nothing recreates its
/// private paths after they are removed. A process is owned when its environment carries the private engine configuration, which the
/// wrapper gives only to its child and so to everything the child starts, or when its command line names a private engine path, as
/// conmon and its cleanup commands do. Processes of other users and processes that cannot be read are never owned. Nothing is stopped.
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
    private readonly string _procRoot;
    private readonly string[] _environmentEntries;
    private readonly string[] _paths;
    private readonly int _self;
    private readonly TimeProvider _time = TimeProvider.System;

    /// <summary>Creates the check for one private engine.</summary>
    /// <param name="procRoot">The process filesystem root.</param>
    /// <param name="environmentEntries">Exact <c>NAME=value</c> entries that only owned processes inherit.</param>
    /// <param name="paths">The private engine roots; they are removed before <see cref="VerifyRemoved"/> runs.</param>
    internal IsolatedPodmanQuiescence(string procRoot, IEnumerable<string> environmentEntries, IEnumerable<string> paths)
    {
        _procRoot = procRoot;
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
