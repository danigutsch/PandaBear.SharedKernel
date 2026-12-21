using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace SharedKernel.PlaywrightMcp.Tool.Tests.Component;

/// <summary>
/// A fake <c>docker</c> script that logs every call, answers context queries, and sleeps while running or removing a
/// container. The sleeping runtime inherits the caller's standard streams, so it is stopped on request and on disposal.
/// </summary>
internal sealed class FakeDockerEngine : IDisposable
{
    private const string RuntimeProcessName = "sleep";

    private readonly TemporaryDirectory _directory = new();
    private readonly string _runtimeProcessIdPath;

    /// <summary>Writes the executable <c>docker</c> script, whose container removal takes <c>removalDelaySeconds</c>.</summary>
    public FakeDockerEngine(int removalDelaySeconds)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("The fake Docker engine requires a POSIX shell.");
        }

        LogPath = Path.Combine(_directory.Path, "docker.log");
        _runtimeProcessIdPath = Path.Combine(_directory.Path, "runtime.pid");
        var scriptPath = Path.Combine(_directory.Path, "docker");
        File.WriteAllText(
            scriptPath,
            $$"""
            #!/bin/sh
            PATH=/usr/bin:/bin
            log='{{LogPath.Replace("'", "'\\''", StringComparison.Ordinal)}}'
            runtime='{{_runtimeProcessIdPath.Replace("'", "'\\''", StringComparison.Ordinal)}}'
            printf '%s\n' "$*" >> "$log"
            case " $* " in
              *" context show "*) printf 'default\n' ;;
              *" context inspect "*) printf 'unix:///var/run/docker.sock\n' ;;
              *" run "*) printf '%s\n' "$$" > "$runtime"; exec {{RuntimeProcessName}} 300 ;;
              *" rm --force "*) sleep {{removalDelaySeconds.ToString(CultureInfo.InvariantCulture)}}; printf 'removed\n' >> "$log" ;;
              *) exit 64 ;;
            esac
            """);
        File.SetUnixFileMode(
            scriptPath,
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    /// <summary>The directory that holds the <c>docker</c> script and so can serve as <c>PATH</c>.</summary>
    public string DirectoryPath => _directory.Path;

    /// <summary>The file the script appends each call's arguments to.</summary>
    public string LogPath { get; }

    /// <summary>Reads the logged calls, or an empty string when nothing was logged.</summary>
    public string ReadLog()
    {
        return File.Exists(LogPath) ? File.ReadAllText(LogPath) : string.Empty;
    }

    /// <summary>Waits until the log shows a <c>run --rm</c> call and the runtime has recorded its process identifier.</summary>
    public async Task WaitUntilRuntimeStarts(CancellationToken ct)
    {
        while (!ReadLog().Contains(" run --rm ", StringComparison.Ordinal) || ReadRuntimeProcessId() is null)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), ct);
        }
    }

    /// <summary>
    /// Kills the sleeping runtime if it is still running. A runtime whose parent exited first belongs to no process
    /// tree the test can kill, and keeps the parent's standard streams open until it ends.
    /// </summary>
    public void StopRuntime()
    {
        if (ReadRuntimeProcessId() is not { } processId)
        {
            return;
        }

        try
        {
            using var runtime = Process.GetProcessById(processId);

            // WHY: the identifier may have been reused after the runtime ended; only the recorded sleep is killed.
            if (string.Equals(runtime.ProcessName, RuntimeProcessName, StringComparison.Ordinal))
            {
                runtime.Kill();
            }
        }
        catch (Exception exception) when (exception is ArgumentException
            or InvalidOperationException
            or Win32Exception)
        {
            // The runtime has already ended.
        }
    }

    /// <summary>Stops the runtime and deletes the temporary directory.</summary>
    public void Dispose()
    {
        StopRuntime();
        _directory.Dispose();
    }

    private int? ReadRuntimeProcessId()
    {
        try
        {
            return int.TryParse(File.ReadAllText(_runtimeProcessIdPath), CultureInfo.InvariantCulture, out var processId)
                ? processId
                : null;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
