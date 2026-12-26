namespace SharedKernel.Backups.Restic;

/// <summary>A machine of the checked inventory.</summary>
/// <param name="Name">The name.</param>
/// <param name="Repository">The repository, or <see langword="null"/> when the machine makes no backup.</param>
/// <param name="DormantReason">Why the machine makes no backup, or <see langword="null"/>.</param>
internal sealed record FleetMachine(string Name, FleetRepository? Repository, string? DormantReason);
