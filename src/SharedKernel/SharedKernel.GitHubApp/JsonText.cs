using System.Text;
using System.Text.Json;

namespace SharedKernel.GitHubApp;

/// <summary>Writes request bodies and reads answers of the GitHub API.</summary>
internal static class JsonText
{
    /// <summary>Writes JSON with <paramref name="write"/> and returns it as text.</summary>
    internal static string Write(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            write(writer);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>Returns the element at the property path, or <see langword="null"/> when any step is absent or not an object.</summary>
    internal static JsonElement? Find(JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (element.ValueKind is not JsonValueKind.Object || !element.TryGetProperty(name, out element))
            {
                return null;
            }
        }

        return element;
    }

    /// <summary>Returns the non-empty string at the property path, or <see langword="null"/> when it is absent or not a string.</summary>
    internal static string? FindString(JsonElement element, params string[] path) =>
        Find(element, path) is { ValueKind: JsonValueKind.String } found && found.GetString() is { Length: > 0 } value ? value : null;

    /// <summary>Returns whether the property at the path is the JSON value <c>true</c>.</summary>
    internal static bool FindTrue(JsonElement element, params string[] path) =>
        Find(element, path) is { ValueKind: JsonValueKind.True };
}
