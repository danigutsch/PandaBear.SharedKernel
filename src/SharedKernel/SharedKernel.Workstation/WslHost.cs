using SharedKernel.IO;

namespace SharedKernel.Workstation;

/// <summary>Tells a WSL distribution from another Linux host.</summary>
internal static class WslHost
{
    /// <summary>Checks that the kernel is the one of WSL.</summary>
    /// <param name="systemRoot">The directory that holds the files of the system.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">It is not.</exception>
    public static async Task Require(string systemRoot, CancellationToken ct)
    {
        if (!await IsWsl(systemRoot, ct).ConfigureAwait(false))
        {
            throw new InvalidOperationException("This host is not a WSL distribution.");
        }
    }

    /// <summary>Reports whether the kernel is the one of WSL.</summary>
    /// <param name="systemRoot">The directory that holds the files of the system.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task<bool> IsWsl(string systemRoot, CancellationToken ct)
    {
        var path = Path.Join(systemRoot, "proc/sys/kernel/osrelease");
        var release = File.Exists(path) ? await BoundedReader.ReadAllText(path, BoundedReader.TextFileLimit, ct).ConfigureAwait(false) : string.Empty;
        return release.Contains("microsoft", StringComparison.OrdinalIgnoreCase);
    }
}
