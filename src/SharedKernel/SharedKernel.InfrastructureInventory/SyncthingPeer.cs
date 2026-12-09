namespace SharedKernel.InfrastructureInventory;

/// <summary>A trusted native Syncthing device and its static transfer address.</summary>
/// <param name="DeviceId">The certificate-derived, checksummed device ID.</param>
/// <param name="Address">The explicit TCP address and port of this peer.</param>
public sealed record SyncthingPeer(string DeviceId, string Address);
