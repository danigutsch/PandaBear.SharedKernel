using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared members of one named configuration document, such as <c>network</c> or <c>encoding</c>, and nothing else.</summary>
/// <param name="Document">The key of the document in <c>/System/Configuration/{key}</c>.</param>
/// <param name="Wanted">The declared members by their JSON names.</param>
internal sealed record JellyfinSettings(string Document, JsonObject Wanted)
{
    /// <summary>Describes each declared member that the server does not match, one line per member.</summary>
    /// <param name="current">The document the server holds.</param>
    internal IReadOnlyList<string> Drift(JsonObject current)
        => [.. Wanted.Where(member => !Same(current[member.Key], member.Value)).Select(member => $"{Document}.{member.Key}: server has {Show(current[member.Key])}, declared {Show(member.Value)}")];

    /// <summary>Returns everything the server holds with the declared members overwritten.</summary>
    /// <remarks>The API replaces the whole named document, so a body with only the declared members would reset every other member to its default.</remarks>
    /// <param name="current">The document the server holds.</param>
    internal JsonObject Merge(JsonObject current)
    {
        var merged = (JsonObject)current.DeepClone();
        foreach (var member in Wanted)
        {
            merged[member.Key] = member.Value!.DeepClone();
        }

        return merged;
    }

    // Lists come back in the server's own order, which is not drift. They are compared as multisets, so a duplicate or an extra entry that nobody declared still is.
    private static bool Same(JsonNode? have, JsonNode? want)
        => have is JsonArray left && want is JsonArray right ? Sorted(left).SequenceEqual(Sorted(right), StringComparer.Ordinal) : JsonNode.DeepEquals(have, want);

    private static IEnumerable<string> Sorted(JsonArray array) => array.Select(static item => item?.ToJsonString() ?? "null").Order(StringComparer.Ordinal);

    private static string Show(JsonNode? node) => node?.ToJsonString() ?? "absent";
}
