using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Asks the server, through the checksum bulk-upload-check endpoint, which files it already holds for the credential's owner.</summary>
internal static class ImmichUploadCheck
{
    private const int Batch = 500;

    /// <summary>Returns a verdict for every key of <paramref name="checksums"/>; a key the server does not answer for is absent, so a gap can never read as proof.</summary>
    /// <exception cref="HttpRequestException">The server refused the request.</exception>
    /// <exception cref="InvalidDataException">An answer is not in the documented shape.</exception>
    public static async Task<IReadOnlyDictionary<string, ImmichUploadVerdict>> Ask(ImmichApi api, IReadOnlyDictionary<string, string> checksums, CancellationToken ct)
    {
        var verdicts = checksums.Keys.ToDictionary(static key => key, static _ => ImmichUploadVerdict.Absent, StringComparer.Ordinal);
        foreach (var chunk in checksums.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Chunk(Batch))
        {
            var request = new JsonObject { ["assets"] = new JsonArray([.. chunk.Select(static pair => (JsonNode)new JsonObject { ["id"] = pair.Key, ["checksum"] = pair.Value })]) };
            var answer = await api.Send(HttpMethod.Post, "assets/bulk-upload-check", request, ct).ConfigureAwait(false) as JsonObject;
            foreach (var result in answer?["results"] as JsonArray ?? throw new InvalidDataException("The Immich response was incomplete or not in the documented shape."))
            {
                Record(verdicts, result as JsonObject ?? throw new InvalidDataException("The Immich response was incomplete or not in the documented shape."));
            }
        }

        return verdicts;
    }

    private static void Record(Dictionary<string, ImmichUploadVerdict> verdicts, JsonObject result)
    {
        // WHY: Only a rejection as a duplicate means the server holds the bytes; any other answer, including an accept, means it does not.
        if (Text(result, "id") is { } id && verdicts.ContainsKey(id) && Text(result, "action") == "reject" && Text(result, "reason") == "duplicate")
        {
            verdicts[id] = Trashed(result) ? ImmichUploadVerdict.Trashed : ImmichUploadVerdict.Present;
        }
    }

    private static string? Text(JsonObject node, string name) => node[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    private static bool Trashed(JsonObject node)
        => node["isTrashed"] switch
        {
            null => false,
            JsonValue value when value.TryGetValue<bool>(out var trashed) => trashed,
            _ => throw new InvalidDataException("The Immich response was incomplete or not in the documented shape.")
        };
}
