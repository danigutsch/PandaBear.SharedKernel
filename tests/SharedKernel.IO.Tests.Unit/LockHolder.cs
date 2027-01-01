using System.Diagnostics;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Another process that holds an exclusive lock on a file until it is killed.</summary>
internal sealed class LockHolder : IDisposable
{
    private const string Flock = "/usr/bin/flock";
    private readonly Process process;

    private LockHolder(Process process) => this.process = process;

    /// <summary>Gets a value indicating whether the shell and the program that holds a lock for a command exist.</summary>
    public static bool IsAvailable => UnixTools.IsAvailable && File.Exists(Flock);

    /// <summary>Starts the process and returns once it holds the lock.</summary>
    public static async Task<LockHolder> Start(string file, CancellationToken ct)
    {
        // WHY: Without --no-fork the shell is a second process that also holds the lock, and a wait for the first one does not wait for it.
        var holder = new LockHolder(Process.Start(new ProcessStartInfo(Flock, ["--exclusive", "--nonblock", "--no-fork", file, UnixTools.Shell, "-c", "echo held; read line"])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
        })!);
        try
        {
            var line = await holder.process.StandardOutput.ReadLineAsync(ct);
            return line == "held" ? holder : throw new InvalidOperationException("The other process did not get the lock.");
        }
        catch
        {
            holder.Dispose();
            throw;
        }
    }

    /// <summary>Ends the process and everything it started without letting it clean up, and waits until it is gone.</summary>
    public async Task Kill(CancellationToken ct)
    {
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync(ct);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!process.HasExited)
        {
            process.Kill(entireProcessTree: true);
        }

        process.Dispose();
    }
}
