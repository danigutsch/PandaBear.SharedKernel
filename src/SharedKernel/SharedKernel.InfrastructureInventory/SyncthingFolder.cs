namespace SharedKernel.InfrastructureInventory;

/// <summary>A send-and-receive folder shared with the selected devices.</summary>
/// <param name="Id">The logical folder ID used by every member.</param>
/// <param name="Directory">A dedicated directory name under the persistent files root.</param>
/// <param name="Devices">Remote device IDs allowed to synchronize this folder.</param>
public sealed record SyncthingFolder(string Id, string Directory, IReadOnlyList<string> Devices);
