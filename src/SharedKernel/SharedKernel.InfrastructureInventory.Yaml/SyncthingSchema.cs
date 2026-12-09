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

    /// <summary>Reads the existing writer's pins and the paths it already owns.</summary>
    /// <exception cref="FormatException">The site fields have an unsupported shape.</exception>
    internal static RetainedSyncthingService Retained(JsonObject node)
    {
        Fields(node, "retained Syncthing service", "id", "type", "host", "storageRoot", "contentRoot", "contentTarget", "deviceId",
            "reviewedConfig", "gui", "guiUser", "syncNetwork", "syncPort", "folders");
        var config = Fields(node["reviewedConfig"], "reviewed native configuration", "path", "sha256");
        var gui = Fields(node["gui"], "native GUI endpoint", "network", "port");
        string Field(string name) => Text(node[name], name);
        return new RetainedSyncthingService(Field("id"), Field("host"), Field("storageRoot"), Field("contentRoot"), Field("contentTarget"),
            Field("deviceId"), Text(config["path"], "path"), Text(config["sha256"], "sha256"),
            new ServiceHttpEndpoint(Text(gui["network"], "network"), Integer(gui, "port")), Field("guiUser"), Field("syncNetwork"),
            Integer(node, "syncPort"), Sequence(node, "folders", ReadFolder));
    }

    private static SyncthingFolder ReadFolder(JsonNode? node)
    {
        var mode = node is JsonObject item && item.Remove("mode", out var declaration)
            ? Text(declaration, "mode") switch
            {
                "sendonly" => SyncthingFolderMode.SendOnly,
                "receiveonly" => SyncthingFolderMode.ReceiveOnly,
                "sendreceive" => SyncthingFolderMode.SendReceive,
                _ => throw new FormatException("Unsupported Syncthing folder mode."),
            }
            : SyncthingFolderMode.SendReceive;
        var folder = Fields(node, "Syncthing folder", "id", "directory", "devices");
        return new SyncthingFolder(Text(folder["id"], "id"), Text(folder["directory"], "directory"),
            Sequence(folder, "devices", device => Text(device, "folder device")))
        { Mode = mode };
    }
}
