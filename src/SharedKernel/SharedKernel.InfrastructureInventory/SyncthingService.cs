namespace SharedKernel.InfrastructureInventory;

/// <summary>Places a private Syncthing transfer listener and its persistent folders on a Linux host.</summary>
/// <param name="Id">Unique resource identifier.</param>
/// <param name="Host">Identifier of the host running the service.</param>
/// <param name="StorageRoot">Absolute directory for the file database and synchronized folders.</param>
/// <param name="Identity">Local device identity.</param>
/// <param name="SyncNetwork">The host network on which to publish the transfer listener.</param>
/// <param name="SyncPort">The host TCP port for transfers.</param>
/// <param name="Peers">Pinned remote devices and their static addresses.</param>
/// <param name="Folders">Folders and their allowed remote devices.</param>
public sealed record SyncthingService(string Id, string Host, string StorageRoot, SyncthingIdentity Identity,
    string SyncNetwork, int SyncPort, IReadOnlyList<SyncthingPeer> Peers, IReadOnlyList<SyncthingFolder> Folders)
    : InventoryService(Id, Host, StorageRoot), ISyncthingService
{
    string ISyncthingService.DeviceId => Identity.DeviceId;

    /// <inheritdoc />
    public override IReadOnlyList<ServicePassword> Credentials => [Identity.Certificate, Identity.PrivateKey];
}
