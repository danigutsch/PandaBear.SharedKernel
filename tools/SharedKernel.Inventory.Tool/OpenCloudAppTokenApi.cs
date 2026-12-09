using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Calls the app-token service of one OpenCloud origin with bounded, deadline-limited requests that never echo a response body.</summary>
/// <param name="http">The non-redirecting client.</param>
/// <param name="server">The instance origin.</param>
/// <param name="timeout">The deadline of each request, including its body.</param>
internal sealed class OpenCloudAppTokenApi(HttpClient http, Uri server, TimeSpan timeout)
{
    private const int MaxBody = 262_144;

    /// <summary>Creates a token for an account; the administrator's own credential is used, and impersonation must be on.</summary>
    /// <exception cref="InvalidDataException">The service refused, or its answer is not a token object. The message never quotes the body.</exception>
    internal async Task<OpenCloudMinted> Mint(AuthenticationHeaderValue admin, string user, string expiry, CancellationToken ct)
    {
        var body = await Send(HttpMethod.Post, $"auth-app/tokens?expiry={Uri.EscapeDataString(expiry)}&userName={Uri.EscapeDataString(user)}", admin, ct).ConfigureAwait(false);
        var shape = Parse(body) is JsonObject document ? document : throw new InvalidDataException("auth-app returned no JSON object.");
        return (string?)shape["token"] is { Length: > 0 } token
            ? new(token, (string?)shape["created_date"] ?? string.Empty, (string?)shape["expiration_date"] ?? string.Empty)
            : throw new InvalidDataException("auth-app returned no token.");
    }

    /// <summary>Lists the tokens that the authenticated account holds. The service lists the caller's own tokens, whatever else the request names.</summary>
    /// <exception cref="InvalidDataException">The service refused, or its answer is not a token list.</exception>
    internal async Task<IReadOnlyList<OpenCloudTokenEntry>> List(AuthenticationHeaderValue account, CancellationToken ct)
    {
        var body = await Send(HttpMethod.Get, "auth-app/tokens", account, ct).ConfigureAwait(false);
        if (Parse(body) is not JsonArray entries)
        {
            throw new InvalidDataException("auth-app returned no token list.");
        }

        return [.. entries.Select(static entry => (string?)entry?["token"] is { Length: > 0 } id
            ? new OpenCloudTokenEntry(id, (string?)entry["created_date"] ?? string.Empty, (string?)entry["expiration_date"] ?? string.Empty)
            : throw new InvalidDataException("auth-app returned a token entry without an identifier."))];
    }

    /// <summary>Deletes one token by the identifier that the list returned, never by its credential.</summary>
    /// <exception cref="InvalidDataException">The service refused.</exception>
    internal async Task Delete(AuthenticationHeaderValue account, string id, CancellationToken ct)
        => _ = await Send(HttpMethod.Delete, $"auth-app/tokens?token={Uri.EscapeDataString(id)}", account, ct).ConfigureAwait(false);

    private static JsonNode? Parse(byte[] body)
    {
        try
        {
            return JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            throw new InvalidDataException($"auth-app returned no JSON ({body.Length} bytes).");
        }
    }

    private async Task<byte[]> Send(HttpMethod method, string relative, AuthenticationHeaderValue authorization, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, new Uri(server, relative));
        request.Headers.Authorization = authorization;
        request.Headers.Accept.ParseAdd("application/json");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidDataException($"auth-app answered {(int)response.StatusCode}.");
        }

        return await BoundedReader.ReadContent(response.Content, MaxBody, deadline.Token).ConfigureAwait(false) ?? throw new InvalidDataException("auth-app answered with an oversized body.");
    }
}
