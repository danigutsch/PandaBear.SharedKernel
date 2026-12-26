namespace SharedKernel.Backups.Restic;

/// <summary>A machine of the inventory. It has either a repository, or the reason why it makes no backup.</summary>
/// <param name="Repository">The path of the repository on the server; its first segment is the account.</param>
/// <param name="AccountPasswordItem">The vault item with the password of the account.</param>
/// <param name="RepositoryPasswordItem">The vault item with the password of the repository.</param>
/// <param name="DormantReason">Why the machine makes no backup.</param>
internal sealed record FleetMachineDocument(
    string? Repository = null, string? AccountPasswordItem = null, string? RepositoryPasswordItem = null, string? DormantReason = null);
