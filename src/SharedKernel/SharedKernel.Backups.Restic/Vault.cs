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
    private const int MaxLength = 8192;

    /// <summary>Returns the credentials of a repository.</summary>
    /// <exception cref="InvalidOperationException">The vault is missing or locked, or has no such value. The message holds no value.</exception>
    public async Task<RepositoryCredentials> Read(FleetRepository repository, CancellationToken cancellationToken)
    {
        var state = await Run(["unlocked"], cancellationToken).ConfigureAwait(false);
        if (state.ExitCode != 0)
        {
            throw new InvalidOperationException("The vault is locked. Unlock it and try again.");
        }

        var accountPassword = await Value(declaration.AccountPasswordField, repository.AccountPasswordItem, cancellationToken).ConfigureAwait(false);
        var password = await Value(declaration.RepositoryPasswordField, repository.RepositoryPasswordItem, cancellationToken).ConfigureAwait(false);
        return new RepositoryCredentials(repository.Address, password, repository.Account, accountPassword);
    }

    private async Task<string> Value(string field, string item, CancellationToken cancellationToken)
    {
        var output = await Run(["get", "--field", field, "--", item], cancellationToken).ConfigureAwait(false);
        var value = output.StandardOutput.TrimEnd('\r', '\n');
        return output.ExitCode == 0 && value.Length is > 0 and <= MaxLength && !value.Any(char.IsControl)
            ? value
            : throw new InvalidOperationException($"The vault has no usable {field} field for the machine.");
    }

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
