using System.Text.Json.Nodes;
using static SharedKernel.InfrastructureInventory.Yaml.SchemaFields;

namespace SharedKernel.InfrastructureInventory.Yaml;

/// <summary>Reads device identities, explicit peer routes and per-folder membership.</summary>
internal static class SyncthingSchema
{
    /// <summary>Reads one complete native peer declaration.</summary>
    /// <exception cref="FormatException">The site fields have an unsupported shape.</exception>
    internal static SyncthingService Read(JsonObject node)
    {
        Fields(node, "Syncthing service", "id", "type", "host", "storageRoot", "deviceId", "certificateParameter", "certificateSecret",
            "keyParameter", "keySecret", "syncNetwork", "syncPort", "peers", "folders");
        string Field(string name) => Text(node[name], name);
        var identity = new SyncthingIdentity(Field("deviceId"), new ServicePassword(Field("certificateParameter"), Field("certificateSecret")),
            new ServicePassword(Field("keyParameter"), Field("keySecret")));
        return new SyncthingService(Field("id"), Field("host"), Field("storageRoot"), identity, Field("syncNetwork"), Integer(node, "syncPort"),
            Sequence(node, "peers", ReadPeer), Sequence(node, "folders", ReadFolder));
    }

    private static SyncthingPeer ReadPeer(JsonNode? node)
    {
        var peer = Fields(node, "Syncthing peer", "deviceId", "address");
        return new SyncthingPeer(Text(peer["deviceId"], "deviceId"), Text(peer["address"], "address"));
    }

    private static SyncthingFolder ReadFolder(JsonNode? node)
    {
        var folder = Fields(node, "Syncthing folder", "id", "directory", "devices");
        return new SyncthingFolder(Text(folder["id"], "id"), Text(folder["directory"], "directory"),
            Sequence(folder, "devices", item => Text(item, "folder device")));
    }
}
