using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic;

/// <summary>Finds the credentials of a repository: in the credential files of this machine, or else in the vault.</summary>
/// <param name="configuration">The configuration.</param>
/// <param name="host">The host.</param>
[SupportedOSPlatform("linux")]
internal sealed class BackupTargets(BackupsConfiguration configuration, BackupHost host)
{
    /// <summary>Returns the target of a declared source.</summary>
    /// <exception cref="InvalidOperationException">The credentials or the root are not valid.</exception>
    public async Task<BackupTarget> Find(BackupSourceDeclaration source, CancellationToken cancellationToken)
    {
        var credentials = await RepositoryCredentials.Read(BackupRules.ResolveHome(source.EnvironmentFile, host.Home), cancellationToken).ConfigureAwait(false);
        var root = SnapshotPath.Archive(BackupRules.ResolveHome(source.Root, host.Home))
            ?? throw new InvalidOperationException("The home directory has characters that restic reads as a pattern.");
        return new BackupTarget(source.Name, credentials, root, source.MaxAgeDays ?? configuration.MaxAgeDays, IsLocal: true);
    }

    /// <summary>Returns the target of a machine that makes a backup.</summary>
    /// <exception cref="InvalidOperationException">No source and no vault has the credentials.</exception>
    public async Task<BackupTarget> Find(FleetMachine machine, FleetInventory inventory, FleetDeclaration fleet, string? root, CancellationToken cancellationToken)
    {
        var repository = machine.Repository!;
        var credentials = await Local(inventory, repository, cancellationToken).ConfigureAwait(false)
            ?? await new Vault(fleet.Vault, host).Read(repository, cancellationToken).ConfigureAwait(false);
        return new BackupTarget(machine.Name, credentials, root, configuration.MaxAgeDays, IsLocal: false);
    }

    /// <summary>Returns the credentials of a declared source that belong to the account of a repository, or <see langword="null"/>.</summary>
    private async Task<RepositoryCredentials?> Local(FleetInventory inventory, FleetRepository repository, CancellationToken cancellationToken)
    {
        foreach (var source in configuration.Sources)
        {
            try
            {
                var local = await RepositoryCredentials.Read(BackupRules.ResolveHome(source.EnvironmentFile, host.Home), cancellationToken).ConfigureAwait(false);
                if (inventory.Owns(local, repository))
                {
                    return local with { Repository = repository.Address };
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                // WHY: The vault can still supply the credentials, and the check of the sources reports this file.
            }
        }

        return null;
    }
}
