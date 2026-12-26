namespace SharedKernel.Backups.Restic;

/// <summary>The repository of a machine and the vault items of its passwords.</summary>
/// <param name="Address">The HTTPS address.</param>
/// <param name="Account">The account on the REST server.</param>
/// <param name="AccountPasswordItem">The vault item with the password of the account.</param>
/// <param name="RepositoryPasswordItem">The vault item with the password of the repository.</param>
internal sealed record FleetRepository(Uri Address, string Account, string AccountPasswordItem, string RepositoryPasswordItem);
