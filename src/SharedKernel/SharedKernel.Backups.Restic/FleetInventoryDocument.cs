namespace SharedKernel.Backups.Restic;

/// <summary>The decrypted JSON shape of the fleet inventory.</summary>
/// <param name="Version">Format version; only <c>1</c> is supported.</param>
/// <param name="Server">The HTTPS address of the restic REST server.</param>
/// <param name="Machines">The machines by name.</param>
internal sealed record FleetInventoryDocument(int Version, string Server, IReadOnlyDictionary<string, FleetMachineDocument> Machines);
