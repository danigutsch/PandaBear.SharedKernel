namespace SharedKernel.Workstation;

/// <summary>Tells a WSL distribution from another Linux host.</summary>
internal static class WslHost
{
    /// <summary>Checks that the kernel is the one of WSL.</summary>
    /// <param name="systemRoot">The directory that holds the files of the system.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">It is not.</exception>
    public static async Task Require(string systemRoot, CancellationToken cancellationToken)
    {
        var path = Path.Join(systemRoot, "proc/sys/kernel/osrelease");
        var release = File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false) : string.Empty;
        if (!release.Contains("microsoft", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("This host is not a WSL distribution.");
        }
    }
}
