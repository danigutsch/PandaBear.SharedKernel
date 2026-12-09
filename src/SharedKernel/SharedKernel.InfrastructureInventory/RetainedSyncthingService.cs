namespace SharedKernel.InfrastructureInventory;

/// <summary>Publishes a dormant Syncthing writer using its existing native identity, configuration, database and files.</summary>
/// <param name="Id">Unique service identifier.</param>
/// <param name="Host">Host owning the retained directories.</param>
/// <param name="StorageRoot">Existing native root containing the config directory.</param>
/// <param name="ContentRoot">Separate existing host directory containing the synchronized folders.</param>
/// <param name="ContentTarget">Original container mount path referenced by the existing folder configuration.</param>
/// <param name="DeviceId">Expected certificate-derived local device identity.</param>
/// <param name="ConfigPath">Site-relative path to the privately reviewed native XML.</param>
/// <param name="ConfigSha256">Digest of the exact reviewed native XML.</param>
/// <param name="Gui">Host interface and port for the authenticated native GUI.</param>
/// <param name="GuiUser">Expected native GUI account.</param>
/// <param name="SyncNetwork">Host interface for both TCP and QUIC transfers.</param>
/// <param name="SyncPort">Host port for both transfer protocols.</param>
/// <param name="Folders">Complete retained folder set, including direction and device membership.</param>
public sealed record RetainedSyncthingService(string Id, string Host, string StorageRoot, string ContentRoot, string ContentTarget,
    string DeviceId, string ConfigPath, string ConfigSha256, ServiceHttpEndpoint Gui, string GuiUser, string SyncNetwork, int SyncPort,
    IReadOnlyList<SyncthingFolder> Folders) : InventoryService(Id, Host, StorageRoot), ISyncthingService;
