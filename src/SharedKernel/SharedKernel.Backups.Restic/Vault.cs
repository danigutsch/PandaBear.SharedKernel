using System.Diagnostics;
using System.Runtime.Versioning;
using SharedKernel.Processes;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads passwords with the declared vault program.</summary>
/// <param name="declaration">The declaration.</param>
/// <param name="host">The host.</param>
[SupportedOSPlatform("linux")]
internal sealed class Vault(VaultDeclaration declaration, BackupHost host)
{
    /// <summary>Returns the credentials of a repository.</summary>
    /// <exception cref="InvalidOperationException">The vault is missing or locked, or has no such value. The message holds no value.</exception>
    public async Task<RepositoryCredentials> Read(FleetRepository repository, CancellationToken cancellationToken) =>
        await new VaultReader(declaration.AccountPasswordField, declaration.RepositoryPasswordField, Run).Read(repository, cancellationToken).ConfigureAwait(false);

    private async Task<ProcessOutput> Run(string[] arguments, CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new(declaration.Program, arguments) { UseShellExecute = false };
        startInfo.Environment.Clear();
        startInfo.Environment["HOME"] = host.Home;
        startInfo.Environment["PATH"] = "/usr/bin:/bin";
        if (RuntimeDirectory.Trusted(host.RuntimeDirectory) is { } runtimeDirectory)
        {
            // WHY: The agent that holds the unlocked vault has its socket there.
            startInfo.Environment["XDG_RUNTIME_DIR"] = runtimeDirectory;
        }

        return await host.Runner.Run(startInfo, null, cancellationToken).ConfigureAwait(false);
    }
}
