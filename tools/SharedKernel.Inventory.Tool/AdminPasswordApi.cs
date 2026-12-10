using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Logs in with candidate administrator passwords and changes the password, sending every value in a form body only.</summary>
/// <remarks>Each session is explicit and independent, because the point of the operator is to tell which value the server accepts.</remarks>
/// <param name="http">The client of the DNS server.</param>
/// <param name="user">The administrator account.</param>
/// <param name="deadline">The deadline of each request, or <see langword="null"/> for twenty seconds.</param>
internal sealed class AdminPasswordApi(HttpClient http, string user, TimeSpan? deadline = null)
{
    /// <summary>Tries one password and returns the session token, or <see langword="null"/> when the server answers that it is not accepted.</summary>
    /// <exception cref="InvalidDataException">The server answered something other than an acceptance or a refusal.</exception>
    internal async Task<string?> Login(string password, CancellationToken ct)
    {
        var json = await Post("user/login", new() { ["user"] = user, ["pass"] = password, ["includeInfo"] = "false" }, null, ct).ConfigureAwait(false);
        return (string?)json["status"] switch
        {
            "ok" => (string?)json["token"] is { Length: > 0 } token ? token : throw Invalid(),
            "error" => null,
            _ => throw Invalid()
        };
    }

    /// <summary>Changes the password of the session's user; <paramref name="current"/> must be the value that opened the session.</summary>
    /// <exception cref="InvalidDataException">The server refused the change.</exception>
    internal async Task Change(string token, string current, string replacement, CancellationToken ct)
    {
        var json = await Post("user/changePassword", new() { ["pass"] = current, ["newPass"] = replacement }, token, ct).ConfigureAwait(false);
        if ((string?)json["status"] != "ok")
        {
            throw new InvalidDataException("The server refused the password change.");
        }
    }

    /// <summary>Closes one session.</summary>
    internal async Task Logout(string token, CancellationToken ct)
        => _ = await Post("user/logout", [], token, ct).ConfigureAwait(false);

    private async Task<JsonObject> Post(string path, Dictionary<string, string> fields, string? token, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(deadline ?? TimeSpan.FromSeconds(20));
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/" + path) { Content = new FormUrlEncodedContent(fields) };
        request.Headers.Authorization = token is null ? null : new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, limit.Token).ConfigureAwait(false);
        var body = response.IsSuccessStatusCode ? await BoundedReader.ReadContent(response.Content, 1_048_576, limit.Token).ConfigureAwait(false) : null;
        return body is not null && JsonNode.Parse(body) is JsonObject json ? json : throw Invalid();
    }

    private static InvalidDataException Invalid() => new("The DNS administration API returned an invalid response.");
}
