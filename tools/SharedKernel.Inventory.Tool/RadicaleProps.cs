using System.Text.Json;

namespace SharedKernel.Inventory.Tool;

/// <summary>Proves that the properties file of a collection survived. A tree whose properties did not survive restores anonymous calendars: the items are there, the display name and component set are not.</summary>
internal static class RadicaleProps
{
    /// <summary>The name of the file that makes a directory a collection.</summary>
    internal const string FileName = ".Radicale.props";

    /// <summary>The largest properties file that is read, in bytes.</summary>
    internal const int Limit = 64 * 1024;

    /// <summary>Checks one properties file.</summary>
    /// <param name="path">The file.</param>
    /// <param name="rel">The relative path of the collection.</param>
    /// <param name="failures">Receives every reason that the file is not usable.</param>
    /// <param name="ct">Cancels the read.</param>
    internal static async Task Check(string path, string rel, List<string> failures, CancellationToken ct)
    {
        var name = $"{rel}/{FileName}";
        var text = await RadicaleText.Read(path, name, Limit, failures, ct).ConfigureAwait(false);
        if (text is null)
        {
            return;
        }

        try
        {
            using var document = JsonDocument.Parse(text);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                failures.Add($"{name}: not a JSON object");
                return;
            }

            // The server rejects any non-string property value on read, which is the same rule the configuration lane's renderer obeys.
            foreach (var property in document.RootElement.EnumerateObject().Where(static p => p.Value.ValueKind != JsonValueKind.String))
            {
                failures.Add($"{name}: {PlacementText.Clean(property.Name)} is {Kind(property.Value.ValueKind)}, and Radicale rejects any non-string prop value on read");
            }
        }
        catch (JsonException)
        {
            failures.Add($"{name}: unreadable (not valid JSON)");
        }
    }

    private static string Kind(JsonValueKind kind) => kind switch
    {
        JsonValueKind.True or JsonValueKind.False => "a boolean",
        JsonValueKind.Number => "a number",
        JsonValueKind.Array => "a list",
        JsonValueKind.Object => "an object",
        _ => "null",
    };
}
