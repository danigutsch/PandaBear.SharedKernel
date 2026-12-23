using System.Text.Json;

namespace SharedKernel.GitHubApp;

/// <summary>Writes request bodies and reads answers of the GitHub API.</summary>
internal static class JsonText
{
    private const int MaxErrorTypeLength = 64;

    /// <summary>Writes JSON with <paramref name="write"/> and returns its UTF-8 bytes.</summary>
    internal static byte[] Write(Action<Utf8JsonWriter> write)
    {
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            write(writer);
        }

        return stream.ToArray();
    }

    /// <summary>Parses an answer of GitHub.</summary>
    /// <exception cref="GitHubAppException">The content is not JSON.</exception>
    internal static JsonDocument Parse(byte[] content)
    {
        try
        {
            return JsonDocument.Parse(content);
        }
        catch (JsonException)
        {
            throw new GitHubAppException("GitHub returned a malformed response.");
        }
    }

    /// <summary>
    /// Describes the <c>errors</c> of a GraphQL answer by their <c>type</c>, or <c>extensions.code</c>, such as
    /// <c>with FORBIDDEN</c>, or returns <see langword="null"/> when the answer has no <c>errors</c>. Only a value of at most
    /// 64 ASCII letters, digits, and underscores is repeated, so a message of GitHub never is.
    /// </summary>
    internal static string? GraphqlErrors(JsonElement root)
    {
        if (Find(root, "errors") is not { } errors)
        {
            return null;
        }

        string[] types = errors.ValueKind is JsonValueKind.Array
            ? [.. errors.EnumerateArray().Select(static error => FindString(error, "type") ?? FindString(error, "extensions", "code")).OfType<string>().Where(IsErrorType).Distinct(StringComparer.Ordinal)]
            : [];
        return types.Length == 0 ? "without an error type" : "with " + string.Join(", ", types);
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

    private static bool IsErrorType(string value) =>
        value.Length <= MaxErrorTypeLength && value.All(static character => char.IsAsciiLetterOrDigit(character) || character == '_');

    /// <summary>Returns whether the property at the path is the JSON value <c>true</c>.</summary>
    internal static bool FindTrue(JsonElement element, params string[] path) =>
        Find(element, path) is { ValueKind: JsonValueKind.True };
}
