namespace SharedKernel.Backups.Restic;

/// <summary>A machine of the checked inventory.</summary>
/// <param name="Name">The name.</param>
/// <param name="Repository">The repository, or <see langword="null"/> when the machine is declared dormant.</param>
/// <param name="DormantReason">Why the machine makes no backup, or <see langword="null"/> with a repository.</param>
/// <param name="BlockedBy">What must happen before the machine makes a backup, or <see langword="null"/>.</param>
internal sealed record FleetMachine(string Name, FleetRepository? Repository, string? DormantReason = null, string? BlockedBy = null);
