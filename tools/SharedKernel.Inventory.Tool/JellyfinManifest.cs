using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the fields of a Jellyfin backup manifest that decide whether the archive can restore anything.</summary>
internal static class JellyfinManifest
{
    /// <summary>Gets a field under either spelling: Jellyfin serializes camelCase by default and PascalCase on request, so both are accepted rather than guessing which writer produced it.</summary>
    /// <param name="owner">The object that holds the field.</param>
    /// <param name="name">The PascalCase name.</param>
    /// <param name="value">The value, when present and not <c>null</c>.</param>
    internal static bool Field(JsonElement owner, string name, out JsonElement value)
    {
        value = default;
        if (owner.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        foreach (var spelling in new[] { char.ToLowerInvariant(name[0]) + name[1..], name })
        {
            if (owner.TryGetProperty(spelling, out value))
            {
                return value.ValueKind != JsonValueKind.Null;
            }
        }

        return false;
    }

    /// <summary>Returns the server version that wrote the archive as text, or <see langword="null"/> when the manifest names none.</summary>
    /// <param name="manifest">The manifest object.</param>
    internal static string? ServerVersion(JsonElement manifest)
        => Field(manifest, "ServerVersion", out var value) && (value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText()) is { Length: > 0 } text ? text : null;

    /// <summary>Returns whether the archive was written with the database, which is what makes it worth keeping: metadata and trickplay regenerate from the media.</summary>
    /// <param name="manifest">The manifest object.</param>
    internal static bool HasDatabase(JsonElement manifest)
        => Field(manifest, "Options", out var options) && Field(options, "Database", out var database) && database.ValueKind == JsonValueKind.True;

    /// <summary>Returns the creation date as short printable text.</summary>
    /// <param name="manifest">The manifest object.</param>
    internal static string Created(JsonElement manifest)
        => Field(manifest, "DateCreated", out var value) && (value.ValueKind == JsonValueKind.String ? value.GetString() : value.GetRawText()) is { Length: > 0 } text
            ? PlacementText.Clean(text) : "an unrecorded date";
}
