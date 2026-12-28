using System.Text.Json;

namespace SharedKernel.Repositories.Forgejo;

/// <summary>Reads the answers of Forgejo.</summary>
internal static class ForgejoAnswers
{
    /// <summary>Reads an answer as JSON.</summary>
    /// <exception cref="InvalidOperationException">The answer is not what Forgejo documents.</exception>
    public static T Read<T>(string operation, byte[] content, Func<JsonElement, T> read)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            return read(document.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new InvalidOperationException($"{operation} returned an invalid answer.", exception);
        }
    }
}
