using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// The requests that every Technitium command shares: a bounded form POST whose credentials travel in the body or the bearer header only, and the sign-in, password change and
/// sign-out of one account. Each session is explicit, so that a caller can tell which credential the server accepted.
/// </summary>
/// <param name="http">The client of the DNS server.</param>
/// <param name="deadline">The deadline of each request, or <see langword="null"/> for twenty seconds.</param>
internal sealed class TechnitiumConnection(HttpClient http, TimeSpan? deadline = null)
{
    /// <summary>Tries one credential.</summary>
    /// <param name="user">The account name.</param>
    /// <param name="password">The password to try.</param>
    /// <param name="permissions">Whether the answer must also report the rights of the account.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <returns>The session token with the whole answer, or <see langword="null"/> when the server answers that the credential is not accepted.</returns>
    /// <exception cref="InvalidDataException">The server answered something other than an acceptance with a session or a refusal.</exception>
    internal async Task<(string Token, JsonObject Answer)?> Login(string user, string password, bool permissions, CancellationToken ct)
    {
        var answer = await Exchange("user/login", new() { ["user"] = user, ["pass"] = password, ["includeInfo"] = permissions ? "true" : "false" }, null, ct).ConfigureAwait(false);
        return Status(answer) switch
        {
            "ok" => (string?)answer!["token"] is { } token && !string.IsNullOrWhiteSpace(token) ? (token, answer) : throw Invalid(),
            "error" => null,
            _ => throw Invalid()
        };
    }

    /// <summary>Changes the password of the session's user.</summary>
    /// <param name="token">The session.</param>
    /// <param name="current">The value that opened the session.</param>
    /// <param name="replacement">The new password.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The server refused the change.</exception>
    internal async Task ChangePassword(string token, string current, string replacement, CancellationToken ct)
    {
        if (Status(await Exchange("user/changePassword", new() { ["pass"] = current, ["newPass"] = replacement }, token, ct).ConfigureAwait(false)) != "ok")
        {
            throw new InvalidDataException("The server refused the password change.");
        }
    }

    /// <summary>Closes one session.</summary>
    /// <exception cref="InvalidDataException">The server did not confirm that the session is closed.</exception>
    internal async Task Logout(string token, CancellationToken ct)
    {
        if (Status(await Exchange("user/logout", [], token, ct).ConfigureAwait(false)) != "ok")
        {
            throw Invalid();
        }
    }

    /// <summary>Posts one form and returns the parsed answer whatever its status, or <see langword="null"/> when it is not a successful JSON object within the bound.</summary>
    /// <param name="path">The path below <c>api/</c>.</param>
    /// <param name="fields">The form fields.</param>
    /// <param name="token">The session, or <see langword="null"/> for the sign-in itself.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <param name="maxBytes">The most bytes of the answer that are read.</param>
    /// <exception cref="JsonException">The answer is not JSON.</exception>
    internal async Task<JsonObject?> Exchange(string path, Dictionary<string, string> fields, string? token, CancellationToken ct, int maxBytes = 1_048_576)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/" + path) { Content = new FormUrlEncodedContent(fields) };
        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        return await OperatorHttp.Send(http, request, deadline ?? TimeSpan.FromSeconds(20), response => response.IsSuccessStatusCode ? maxBytes : null,
            static (_, body) => body is null ? null : JsonNode.Parse(body) as JsonObject, ct).ConfigureAwait(false);
    }

    private static string? Status(JsonObject? answer) => (string?)answer?["status"];

    private static InvalidDataException Invalid() => new("The DNS administration API returned an invalid response.");
}
