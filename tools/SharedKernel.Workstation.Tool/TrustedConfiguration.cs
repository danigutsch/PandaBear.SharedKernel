using SharedKernel.IO;

namespace SharedKernel.Workstation.Tool;

/// <summary>Reads the configuration for a command that can run with administrator rights or sends a secret.</summary>
internal static class TrustedConfiguration
{
    /// <summary>
    /// Reads the configuration only when no other account can change it. A plan without administrator rights uses it too when an apply needs
    /// them, so it reports the problem first.
    /// </summary>
    /// <param name="directory">The root.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">Another account can change the configuration, or it is missing or invalid.</exception>
    /// <exception cref="IOException">The configuration is a link or cannot be read.</exception>
    public static async Task<WorkstationConfiguration> Read(string directory, CancellationToken cancellationToken) =>
        OperatingSystem.IsLinux() || OperatingSystem.IsWindows()
            ? await WorkstationConfiguration.ReadTrusted(FilePaths.ResolveLinks(directory), cancellationToken).ConfigureAwait(false)

            // WHY: Every command that uses this method refuses other systems, and that reason is the useful one there.
            : await WorkstationConfiguration.Read(directory, cancellationToken).ConfigureAwait(false);
}
