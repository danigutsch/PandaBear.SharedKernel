using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the server with GET requests only and returns what differs from the declaration.</summary>
internal sealed class JellyfinPlanner(JellyfinApi api, JellyfinSite site, IReadOnlyDictionary<string, string> secrets)
{
    /// <summary>Compares every declared section and returns one change per document, account or library that differs.</summary>
    /// <param name="session">The administrator session.</param>
    /// <param name="ct">Cancels the reads.</param>
    public async Task<IReadOnlyList<JellyfinChange>> Plan(JellyfinSession session, CancellationToken ct)
    {
        var changes = new List<JellyfinChange>();
        foreach (var settings in site.Settings)
        {
            var current = await api.Document($"System/Configuration/{settings.Document}", session, ct).ConfigureAwait(false);
            if (settings.Drift(current) is { Count: > 0 } drift)
            {
                changes.Add(new(drift, async token => await api.Send(HttpMethod.Post, $"System/Configuration/{settings.Document}", session, settings.Merge(current), token).ConfigureAwait(false)));
            }
        }

        if (site.Roster is { } roster)
        {
            changes.AddRange(await new JellyfinUserPlanner(api, roster, site.Administrator.Name, secrets).Plan(session, ct).ConfigureAwait(false));
        }

        if (site.Libraries.Count > 0)
        {
            changes.AddRange(await Libraries(session, ct).ConfigureAwait(false));
        }

        return changes;
    }

    private async Task<IEnumerable<JellyfinChange>> Libraries(JellyfinSession session, CancellationToken ct)
    {
        var folders = await api.List("Library/VirtualFolders", session, ct).ConfigureAwait(false);
        var live = folders.GroupBy(static folder => (string?)folder["Name"] ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, static group => group.First(), StringComparer.OrdinalIgnoreCase);
        return site.Libraries.Select(library => live.TryGetValue(library.Name, out var folder) ? Existing(library, folder) : Create(library, session)).OfType<JellyfinChange>();
    }

    // A library of another type or on another path is reported and left for a person: changing a type means deleting the library, which throws away its metadata.
    private static JellyfinChange? Existing(JellyfinLibrary library, JsonObject folder)
    {
        if ((string?)folder["CollectionType"] != library.CollectionType)
        {
            return new([$"library {library.Name}: type is {(string?)folder["CollectionType"] ?? "absent"}, declared {library.CollectionType}; changing it deletes the library, so a person must"], null);
        }

        return folder["Locations"] is JsonArray locations && locations.Any(location => (string?)location == library.Path)
            ? null : new([$"library {library.Name}: {library.Path} is not one of its folders; a person must change it"], null);
    }

    private JellyfinChange Create(JellyfinLibrary library, JellyfinSession session)
        => new([$"library {library.Name}: missing, declared at {library.Path}"], async token => await api.Send(HttpMethod.Post,
            $"Library/VirtualFolders?name={Uri.EscapeDataString(library.Name)}&collectionType={Uri.EscapeDataString(library.CollectionType)}&refreshLibrary=true", session,
            new JsonObject { ["LibraryOptions"] = new JsonObject { ["PathInfos"] = new JsonArray(new JsonObject { ["Path"] = library.Path }) } }, token).ConfigureAwait(false));
}
