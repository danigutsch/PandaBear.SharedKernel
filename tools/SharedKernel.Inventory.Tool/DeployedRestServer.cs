using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>A private restic repository server.</summary>
internal sealed class DeployedRestServer(RestServerService rest) : DeployedService(rest.Id, rest.StorageRoot, rest.ExternalNetworks)
{
    /// <inheritdoc />
    internal override string StorageKind => "rest-server";

    /// <inheritdoc />
    internal override void Describe(string process, ServiceLayout layout)
    {
        layout.Write("/data", StorageRoot);
        layout.Publish("8000/tcp", rest.Http);
    }

    /// <inheritdoc />
    internal override async Task<string?> Unready(IProcessRunner observer, InventoryHost host, string process, string container, CancellationToken token)
        => await RestServerReadback.Check(observer, host, rest, container, token).ConfigureAwait(false) ? null : "restore protected REST repository readiness for " + process;
}
