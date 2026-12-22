using System.Text.Json;

namespace SharedKernel.HttpClients;

/// <summary>Reads the error code of a problem body. The rest of the body is never kept.</summary>
internal static class HttpProblemCode
{
    private const string Member = "code";
    private const int MaximumBodyBytes = 64 * 1024;
    private const int MaximumCodeLength = 128;

    /// <summary>Reads the code of a failed response whose body is unread.</summary>
    /// <param name="content">The response content.</param>
    /// <param name="clientLimit">The largest body that the client accepts.</param>
    /// <param name="callerToken">The caller's token; only its cancellation propagates.</param>
    /// <param name="ct">The token of the request, which also ends at the client timeout.</param>
    /// <returns>The code, or <see langword="null"/> when the body has none or cannot be read.</returns>
    /// <exception cref="OperationCanceledException">The caller canceled the request.</exception>
    public static async Task<string?> Read(HttpContent content, int clientLimit, CancellationToken callerToken, CancellationToken ct)
    {
        if (!HttpJsonBody.HasJsonContentType(content))
        {
            return null;
        }

        try
        {
            var body = await HttpJsonBody.Read(content, Math.Min(clientLimit, MaximumBodyBytes), ct).ConfigureAwait(false);
            return Parse(body.Content);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            return null;
        }
    }

    /// <summary>Gets the code from a problem body.</summary>
    /// <param name="body">The body text, or <see langword="null"/> when it could not be read.</param>
    /// <returns>The code, or <see langword="null"/> when the body has no usable one.</returns>
    public static string? Parse(string? body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return document.RootElement.ValueKind is JsonValueKind.Object
                && document.RootElement.TryGetProperty(Member, out var member)
                && member.ValueKind is JsonValueKind.String
                && member.GetString() is { Length: > 0 and <= MaximumCodeLength } code
                && code.All(static character => char.IsBetween(character, '!', '~'))
                    ? code
                    : null;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // WHY: invalid JSON, or text that is not valid Unicode: the server sent no usable code, and the outcome keeps its status.
            return null;
        }
    }
}
