using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>Merges the lists of Windows Terminal, whose entries have a name of their own.</summary>
internal static class TerminalEntries
{
    private const string Guid = "guid";
    private const string Type = "type";
    private const string RemainingProfiles = "remainingProfiles";
    private const string ColorScheme = "colorScheme";

    /// <summary>Reports whether a member of the settings is a list with named entries.</summary>
    public static bool IsKnown(string name) => name is "actions" or "keybindings" or "newTabMenu" or "schemes" or "themes";

    /// <summary>Sets the declared members of every entry with the same name, and adds an entry that is missing.</summary>
    /// <param name="entries">The installed list.</param>
    /// <param name="declared">The declared list.</param>
    /// <param name="list">The name of the list.</param>
    /// <exception cref="InvalidOperationException">A declared entry has no name.</exception>
    public static void Merge(JsonArray entries, JsonNode? declared, string list)
    {
        if (declared is not JsonArray items)
        {
            throw new InvalidOperationException($"{list} must be an array in the source.");
        }

        foreach (var item in items)
        {
            if (item is not JsonObject entry || Name(entry, list, entry) is not { } name)
            {
                throw new InvalidOperationException($"Every entry of {list} in the source must be an object with {Needs(list)}.");
            }

            JsonObject[] matches = [.. entries.OfType<JsonObject>().Where(existing => Name(existing, list, entry) == name)];
            foreach (var match in matches)
            {
                MergeObject(match, entry);
            }

            if (matches.Length == 0 && IsAdded(entries, entry, list))
            {
                entries.Add(entry.DeepClone());
            }
        }
    }

    /// <summary>Sets the declared members of an object. A member that is an object keeps its other members.</summary>
    public static void MergeObject(JsonObject target, JsonObject declared)
    {
        foreach (var (name, value) in declared)
        {
            if (value is not JsonObject members)
            {
                target[name] = value?.DeepClone();
                continue;
            }

            if (name == ColorScheme && target[name] is JsonValue scheme)
            {
                // WHY: One scheme stands for both themes. The one that is not declared stays.
                target[name] = new JsonObject { ["dark"] = scheme.DeepClone(), ["light"] = scheme.DeepClone() };
            }

            if (target[name] is not JsonObject nested)
            {
                nested = [];
                target[name] = nested;
            }

            MergeObject(nested, members);
        }
    }

    private static string Needs(string list) => list switch
    {
        "actions" => "an id",
        "keybindings" => "one key chord as keys",
        "newTabMenu" => "a type",
        "profiles" => "a guid, or a name",
        _ => "a name",
    };

    /// <summary>Returns what an entry is found by, or <see langword="null"/>. A profile is found by what the declared one has.</summary>
    private static string? Name(JsonObject entry, string list, JsonObject declared) => list switch
    {
        "actions" => Text(entry["id"]),
        "keybindings" => KeyChord(entry["keys"]),
        "newTabMenu" => Text(entry[Type]),
        "profiles" when declared.ContainsKey(Guid) => System.Guid.TryParse(Text(entry[Guid]), out var id) ? id.ToString() : null,
        "profiles" => Text(entry["name"]) is { } name ? $"{Text(entry["source"])}\n{name}" : null,
        _ => Text(entry["name"]),
    };

    /// <summary>
    /// Reports whether a missing entry is added. A profile without a GUID comes from a generator of Windows Terminal, so only an installed one
    /// is changed. The menu can have the remaining profiles only once, also inside a folder.
    /// </summary>
    private static bool IsAdded(JsonArray entries, JsonObject entry, string list) => list switch
    {
        "profiles" => entry.ContainsKey(Guid),
        "newTabMenu" => Text(entry[Type]) != RemainingProfiles || !HasRemainingProfiles(entries),
        _ => true,
    };

    private static bool HasRemainingProfiles(JsonArray entries) => entries.OfType<JsonObject>().Any(static entry =>
        Text(entry[Type]) == RemainingProfiles || (entry["entries"] is JsonArray nested && HasRemainingProfiles(nested)));

    private static string? Text(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>Returns the keys in one order and one case, because <c>ctrl+shift+f</c> and <c>Shift+Ctrl+F</c> are the same chord.</summary>
    private static string? KeyChord(JsonNode? keys) => Text(keys is JsonArray { Count: 1 } sequence ? sequence[0] : keys) is { } text
        ? string.Join('+', text.Split('+', StringSplitOptions.TrimEntries).Order(StringComparer.OrdinalIgnoreCase)).ToUpperInvariant()
        : null;
}
