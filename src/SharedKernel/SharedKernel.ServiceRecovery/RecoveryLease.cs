using System.Diagnostics;

namespace SharedKernel.ServiceRecovery;

/// <summary>A native container name serializes recovery clients. Closing its standard input releases the reservation.</summary>
internal sealed class RecoveryLease(Process process) : IAsyncDisposable
{
    /// <summary>Obtains a daemon-scoped lock for the selected database container.</summary>
    /// <exception cref="RecoveryException">The selected source, target or native operation did not satisfy the recovery preconditions.</exception>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The successful caller owns the live lock. Failed acquisition closes the child process in the catch block.")]
    internal static async Task<RecoveryLease> Acquire(RecoveryInstance instance, CancellationToken ct)
    {
        var name = "service-recovery-" + instance.Cluster;
        var start = instance.Docker.StartInfo(["run", "--rm", "--name", name, "--network", "none", "--read-only", "--interactive", "--entrypoint", "sh", instance.Image,
            "-ec", "echo acquired; cat >/dev/null"]);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromMinutes(1));
        var process = Process.Start(start) ?? throw new RecoveryException("The native recovery lock could not start.");
        var lease = new RecoveryLease(process);
        try
        {
            process.BeginErrorReadLine();
            if (await process.StandardOutput.ReadLineAsync(limit.Token).ConfigureAwait(false) != "acquired")
            {
                throw new RecoveryException("Another operator owns the recovery lock or the runtime refused it.");
            }

            return lease;
        }
        catch
        {
            await lease.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Releases standard input and waits for the runtime to remove the lock.</summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            process.StandardInput.Close();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }

            process.Dispose();
        }
    }
}
