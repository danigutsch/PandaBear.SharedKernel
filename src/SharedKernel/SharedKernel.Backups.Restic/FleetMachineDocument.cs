namespace SharedKernel.Backups.Restic;

/// <summary>A machine of the inventory. It has either a repository, or the reason why it makes no backup.</summary>
/// <param name="Repository">The path of the repository on the server; its first segment, which can be the only one, is the account.</param>
/// <param name="AccountPasswordItem">The vault item with the password of the account.</param>
/// <param name="RepositoryPasswordItem">The vault item with the password of the repository.</param>
/// <param name="DormantReason">Why the machine makes no backup.</param>
/// <param name="BlockedBy">What must happen before a dormant machine makes a backup.</param>
internal sealed record FleetMachineDocument(
    string? Repository = null, string? AccountPasswordItem = null, string? RepositoryPasswordItem = null, string? DormantReason = null, string? BlockedBy = null);
