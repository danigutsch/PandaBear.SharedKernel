using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SharedKernel.Secrets;

/// <summary>Lets a canceled process that shares the terminal of the caller end by itself.</summary>
internal static class AttachedProcess
{
    private static readonly TimeSpan SignalDelay = TimeSpan.FromMilliseconds(250);

    /// <summary>Asks a process to end, unless the terminal already did, and reports whether it ended within the grace period.</summary>
    public static async Task<bool> EndsByItself(Process process, Task interrupted, TimeSpan gracePeriod)
    {
        await Task.WhenAny(interrupted, Task.Delay(SignalDelay, TimeProvider.System, CancellationToken.None)).ConfigureAwait(false);
        if (!interrupted.IsCompleted && !Terminate(process))
        {
            return false;
        }

        try
        {
            using CancellationTokenSource limit = new(gracePeriod);
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>Sends SIGTERM and reports whether waiting makes sense. Windows has no such signal.</summary>
    private static bool Terminate(Process process)
    {
        try
        {
            return process.HasExited || (!OperatingSystem.IsWindows() && process.SafeHandle.Signal(PosixSignal.SIGTERM)) || process.HasExited;
        }
        catch (Exception exception) when (exception is InvalidOperationException or Win32Exception)
        {
            return process.HasExited;
        }
    }
}
