using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic;

/// <summary>Finds the credentials of a repository: in the credential files of this machine, or in the vault.</summary>
/// <param name="configuration">The configuration.</param>
/// <param name="host">The host.</param>
/// <param name="options">Whether only the credential files may be used.</param>
[SupportedOSPlatform("linux")]
internal sealed class BackupTargets(BackupsConfiguration configuration, BackupHost host, BackupCheckOptions options)
{
    private const string CredentialFile = "credential file";
    private const string VaultProgram = "vault";

    /// <summary>Returns the target of a declared source.</summary>
    /// <exception cref="InvalidOperationException">The credentials or the root are not valid.</exception>
    public async Task<BackupTarget> Find(BackupSourceDeclaration source, CancellationToken cancellationToken)
    {
        var credentials = await RepositoryCredentials.Read(BackupRules.ResolveHome(source.EnvironmentFile, host.Home), cancellationToken).ConfigureAwait(false);
        var root = SnapshotPath.Archive(BackupRules.ResolveHome(source.Root, host.Home))
            ?? throw new InvalidOperationException("The home directory has characters that restic reads as a pattern.");
        return new BackupTarget(source.Name, credentials, root, source.MaxAgeDays ?? configuration.MaxAgeDays, CredentialFile);
    }

    /// <summary>Returns the target of a machine that makes a backup, with the credentials of a file of this machine or else of the vault.</summary>
    /// <exception cref="InvalidOperationException">No source and no vault has the credentials.</exception>
    public async Task<BackupTarget> Find(FleetMachine machine, FleetInventory inventory, FleetDeclaration fleet, string? root, CancellationToken cancellationToken)
    {
        if (await Local(inventory, machine.Repository!, cancellationToken).ConfigureAwait(false) is { } local)
        {
            return Target(machine, local, root, CredentialFile);
        }

        return options.UsesOnlyCredentialFiles
            ? throw new InvalidOperationException("No readable credential file of this machine belongs to the account of the repository.")
            : await FindInVault(machine, fleet, root, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Returns the target of a restore proof of a machine. Its credentials come only from the vault unless the options exclude it, because the
    /// proof must show that the vault has what a recovery without that machine needs.
    /// </summary>
    /// <exception cref="InvalidOperationException">The credentials are not found.</exception>
    public async Task<BackupTarget> FindForProof(FleetMachine machine, FleetInventory inventory, FleetDeclaration fleet, string? root, CancellationToken cancellationToken) =>
        options.UsesOnlyCredentialFiles
            ? await Find(machine, inventory, fleet, root, cancellationToken).ConfigureAwait(false)
            : await FindInVault(machine, fleet, root, cancellationToken).ConfigureAwait(false);

    private async Task<BackupTarget> FindInVault(FleetMachine machine, FleetDeclaration fleet, string? root, CancellationToken cancellationToken) =>
        Target(machine, await new Vault(fleet.Vault, host).Read(machine.Repository!, cancellationToken).ConfigureAwait(false), root, VaultProgram);

    private BackupTarget Target(FleetMachine machine, RepositoryCredentials credentials, string? root, string source) =>
        new(machine.Name, credentials, root, configuration.MaxAgeDays, source);

    /// <summary>
    /// Returns the credentials of the declared source with exactly this repository, or else of the first one of the same account, or
    /// <see langword="null"/>.
    /// </summary>
    private async Task<RepositoryCredentials?> Local(FleetInventory inventory, FleetRepository repository, CancellationToken cancellationToken)
    {
        RepositoryCredentials? sameAccount = null;
        foreach (var source in configuration.Sources)
        {
            try
            {
                var local = await RepositoryCredentials.Read(BackupRules.ResolveHome(source.EnvironmentFile, host.Home), cancellationToken).ConfigureAwait(false);
                if (!inventory.Owns(local, repository))
                {
                    continue;
                }

                var isExact = BackupRules.IsSameEndpoint(local.Repository, repository.Address);
                local = local with { Repository = repository.Address };
                if (isExact)
                {
                    return local;
                }

                // WHY: Another repository of the account can have another password, so an exact file that comes later counts more.
                sameAccount ??= local;
            }
            catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
            {
                // WHY: Another file or the vault can still supply the credentials, and the check of the sources reports this file.
            }
        }

        return sameAccount;
    }
}
