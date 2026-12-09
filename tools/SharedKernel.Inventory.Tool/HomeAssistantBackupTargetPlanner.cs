using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Decides, from the supervisor's own listing of its mounts, what would make the declared backup mount true.</summary>
internal static class HomeAssistantBackupTargetPlanner
{
    /// <summary>The mount does not exist.</summary>
    internal const string Create = "create";
    /// <summary>The mount exists with another type, usage, server or path; backups would land where nothing pushes them off the box and look exactly like backups working.</summary>
    internal const string Update = "update";
    /// <summary>The mount is not the default backup location; without it the appliance keeps writing to its own storage and the mount sits empty.</summary>
    internal const string SetDefault = "set-default";

    /// <summary>Lists what is not yet true. Pure: it needs no connection and no credential.</summary>
    /// <exception cref="InvalidDataException">The listing is not an object with an array of mounts.</exception>
    internal static IReadOnlyList<string> Plan(JsonObject live, IReadOnlyDictionary<string, string> desired)
    {
        var actions = new List<string>();
        var current = Find(live, desired["name"]);
        if (current is null)
        {
            actions.Add(Create);
        }
        else if (desired.Any(field => (string?)current[field.Key] != field.Value))
        {
            actions.Add(Update);
        }

        if ((string?)live["default_backup_mount"] != desired["name"])
        {
            actions.Add(SetDefault);
        }

        return actions;
    }

    /// <summary>Reads the state of the named mount, or null when it is absent or reports none.</summary>
    /// <exception cref="InvalidDataException">The listing is not an object with an array of mounts.</exception>
    internal static string? State(JsonObject live, string name) => (string?)Find(live, name)?["state"];

    private static JsonObject? Find(JsonObject live, string name)
        => (live["mounts"] ?? new JsonArray()) is JsonArray mounts ? mounts.OfType<JsonObject>().FirstOrDefault(mount => (string?)mount["name"] == name)
            : throw new InvalidDataException("The mount listing is not an array.");
}
