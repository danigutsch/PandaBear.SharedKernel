using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>A Syncthing peer whose settings are generated at start.</summary>
internal sealed class DeployedSyncthing(SyncthingService sync) : DeployedService(sync.Id, sync.StorageRoot, sync.ExternalNetworks)
{
    /// <inheritdoc />
    internal override string StorageKind => "syncthing";

    /// <inheritdoc />
    internal override string User => "1000:1000";

    /// <inheritdoc />
    internal override bool RecreatesWhenUnready => true;

    /// <inheritdoc />
    internal override void Describe(string process, ServiceLayout layout)
    {
        layout.Write("/var/syncthing", StorageRoot);
        layout.Publish("22000/tcp", sync.SyncNetwork, sync.SyncPort);
    }

    /// <inheritdoc />
    internal override async Task<string?> Unready(IProcessRunner observer, InventoryHost host, string process, string container, CancellationToken token)
        => await SyncthingReadback.Check(observer, sync, container, token).ConfigureAwait(false) ? null : "restore Syncthing control settings for " + process;
}
