using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Android;

/// <summary>The settings of an app in Obtainium that a declaration owns. Every other setting stays as it is on the phone.</summary>
internal static class ManagedAppSettings
{
    private static readonly JsonObject Defaults = new()
    {
        ["apkFilterRegEx"] = string.Empty,
        ["invertAPKFilter"] = false,
        ["filterReleaseTitlesByRegEx"] = string.Empty,
        ["includePrereleases"] = false,
        ["fallbackToOlderReleases"] = true,
        ["sortMethodChoice"] = "date",
        ["verifyLatestTag"] = false,
        ["versionDetection"] = true,
        ["trackOnly"] = false,
        ["allowIdChange"] = false,
        ["overrideSource"] = null,
        ["includeDrafts"] = false,
        ["invertReleaseTitlesFilter"] = false,
        ["filterReleaseNotesByRegEx"] = string.Empty,
        ["invertReleaseNotesFilter"] = false,
        ["useLatestAssetDateAsReleaseDate"] = false,
        ["GHReqPrefix"] = string.Empty,
    };

    /// <summary>The settings that change which release Obtainium installs or which host it asks, and that the release check applies only with their defaults.</summary>
    private static readonly string[] DefaultsOnly =
        ["includeDrafts", "invertReleaseTitlesFilter", "filterReleaseNotesByRegEx", "invertReleaseNotesFilter", "useLatestAssetDateAsReleaseDate", "GHReqPrefix"];

    /// <summary>Returns the defaults with the declared values of one app.</summary>
    /// <param name="app">The entry, whose optional <c>obtainium</c> member holds the values.</param>
    /// <param name="description">Names the entry at the start of an error.</param>
    /// <exception cref="InvalidOperationException">A setting is unknown or has a value of the wrong type.</exception>
    public static JsonObject Read(JsonObject app, string description)
    {
        var settings = Defaults.DeepClone().AsObject();
        if (app["obtainium"] is not { } declared)
        {
            return settings;
        }

        foreach (var (name, value) in declared as JsonObject ?? throw new InvalidOperationException($"{description}: obtainium must be an object."))
        {
            if (!IsValid(name, value))
            {
                throw new InvalidOperationException($"{description}: obtainium holds an unknown setting or a value of the wrong type.");
            }

            settings[name] = value?.DeepClone();
        }

        return settings;
    }

    /// <summary>Returns the name of a setting with a value that the release check does not apply, or <see langword="null"/>.</summary>
    /// <param name="settings">The result of <see cref="Read"/>.</param>
    public static string? NotEvaluated(JsonObject settings) =>
        DefaultsOnly.FirstOrDefault(name => !JsonNode.DeepEquals(settings[name], Defaults[name]));

    private static bool IsValid(string name, JsonNode? value)
    {
        if (!Defaults.TryGetPropertyValue(name, out var initial))
        {
            return false;
        }

        var kind = value?.GetValueKind() ?? JsonValueKind.Null;
        return initial?.GetValueKind() switch
        {
            null => kind is JsonValueKind.Null or JsonValueKind.String,
            JsonValueKind.String => kind == JsonValueKind.String,
            _ => kind is JsonValueKind.True or JsonValueKind.False,
        };
    }
}
