using System.Globalization;
using SharedKernel.InfrastructureInventory;

namespace SharedKernel.Inventory.Tool;

/// <summary>The bind mounts and published sockets that a deployed process must have, and no other.</summary>
/// <param name="host">The host whose declared addresses the sockets are bound to.</param>
internal sealed class ServiceLayout(InventoryHost host)
{
    /// <summary>Gets the managed state root of the host, which holds the published configuration files.</summary>
    internal string StateRoot => host.Management!.StateRoot;

    /// <summary>Gets the expected source and access of each mount by its path in the container.</summary>
    internal Dictionary<string, (string Source, bool Writable)> Mounts { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the expected host address and port of each published container port.</summary>
    internal Dictionary<string, (string Address, string Port)> Ports { get; } = new(StringComparer.Ordinal);

    /// <summary>Expects a writable bind of a declared directory.</summary>
    internal void Write(string target, string source) => Mounts.Add(target, (source, true));

    /// <summary>Expects a read-only bind.</summary>
    internal void Read(string target, string source) => Mounts.Add(target, (source, false));

    /// <summary>Expects a container port to be published on the host's address in one network.</summary>
    internal void Publish(string containerPort, string network, int port)
        => Ports.Add(containerPort, (host.Addresses.Single(entry => entry.NetworkId == network).Value, port.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Expects the HTTP port to be published when the declaration exposes it, and to stay private otherwise.</summary>
    internal void Publish(string containerPort, ServiceHttpEndpoint? http)
    {
        if (http is not null)
        {
            Publish(containerPort, http.Network, http.Port);
        }
    }
}
