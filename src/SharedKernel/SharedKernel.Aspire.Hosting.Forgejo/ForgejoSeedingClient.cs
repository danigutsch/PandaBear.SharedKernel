using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Aspire.Hosting;

/// <summary>The requests of the Forgejo API that set up one repository, signed in as the administrator who owns it.</summary>
/// <param name="client">The HTTP client.</param>
/// <param name="server">The address of the server.</param>
/// <param name="owner">The administrator.</param>
/// <param name="password">The administrator's password.</param>
/// <param name="repository">The repository name.</param>
internal sealed class ForgejoSeedingClient(HttpClient client, Uri server, string owner, string password, string repository)
{
    private const string Branch = "main";
    private readonly Uri _api = new(server, "/api/v1/");
    private readonly AuthenticationHeaderValue _administrator = new("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{owner}:{password}")));
    private readonly string _repository = $"repos/{owner}/{repository}";

    /// <summary>Returns whether the server still accepts an access token.</summary>
    internal async Task<bool> Accepts(string token, CancellationToken ct) =>
        await Send(HttpMethod.Get, "user", null, ct, authorization: new AuthenticationHeaderValue("token", token), tolerated: HttpStatusCode.Unauthorized).ConfigureAwait(false) is not null;

    /// <summary>Replaces the access token that a previous run issued for this repository; the server shows a token only once.</summary>
    /// <exception cref="ForgejoSeedingException">The server refused a request or its answer lacks a value.</exception>
    internal async Task<string> IssueToken(CancellationToken ct)
    {
        var name = "aspire-" + repository;
        await Send(HttpMethod.Delete, $"users/{owner}/tokens/{name}", null, ct, tolerated: HttpStatusCode.NotFound).ConfigureAwait(false);
        var request = new JsonObject { ["name"] = name, ["scopes"] = new JsonArray("read:user", "write:issue", "write:repository") };
        var token = await Send(HttpMethod.Post, $"users/{owner}/tokens", request, ct).ConfigureAwait(false);
        return (string?)token?["sha1"] ?? throw new ForgejoSeedingException($"POST users/{owner}/tokens", "the answer has no token");
    }

    /// <summary>Creates the repository when it is missing and returns whether it has no commit yet.</summary>
    internal async Task<bool> EnsureRepository(CancellationToken ct)
    {
        var existing = await Send(HttpMethod.Get, _repository, null, ct, tolerated: HttpStatusCode.NotFound).ConfigureAwait(false);
        if (existing is not null)
        {
            return (bool?)existing["empty"] == true;
        }

        await Send(HttpMethod.Post, "user/repos", new JsonObject { ["name"] = repository, ["default_branch"] = Branch }, ct).ConfigureAwait(false);
        return true;
    }

    /// <summary>Adds the files in one commit.</summary>
    internal async Task Commit(IEnumerable<(string Path, byte[] Content)> files, CancellationToken ct)
    {
        var changes = new JsonArray([.. files.Select(static file => new JsonObject
        {
            ["operation"] = "create",
            ["path"] = file.Path,
            ["content"] = Convert.ToBase64String(file.Content),
        })]);
        var request = new JsonObject { ["branch"] = Branch, ["message"] = "Add the initial files", ["files"] = changes };
        await Send(HttpMethod.Post, _repository + "/contents", request, ct).ConfigureAwait(false);
    }

    /// <summary>Opens the issues that are missing, each as its author, and labels them as the administrator, because an outsider may not.</summary>
    /// <exception cref="ForgejoSeedingException">The server refused a request or its answer lacks a value.</exception>
    internal async Task EnsureIssues(IReadOnlyList<ForgejoSeedIssue> issues, CancellationToken ct)
    {
        if (issues.Count == 0)
        {
            return;
        }

        var labels = await ReadIds(_repository + "/labels", "name", "id", ct).ConfigureAwait(false);
        var opened = await ReadIds(_repository + "/issues", "title", "number", ct).ConfigureAwait(false);
        foreach (var issue in issues)
        {
            if (!opened.TryGetValue(issue.Title, out var number))
            {
                number = await Open(issue, ct).ConfigureAwait(false);
                opened.Add(issue.Title, number);
            }

            if (issue.Labels.Count > 0)
            {
                await Label(number, issue.Labels, labels, ct).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Creates a webhook in place of those with the same path. Forgejo ignores a new secret when a webhook is edited.</summary>
    /// <exception cref="ForgejoSeedingException">The server refused a request.</exception>
    internal async Task ReplaceWebhook(Uri address, string secret, IReadOnlyList<string> events, CancellationToken ct)
    {
        var path = _repository + "/hooks";
        var existing = await Send(HttpMethod.Get, path + "?limit=50", null, ct).ConfigureAwait(false);
        foreach (var hook in existing?.AsArray() ?? [])
        {
            if (Uri.TryCreate((string?)hook!["config"]?["url"], UriKind.Absolute, out var known) && known.AbsolutePath == address.AbsolutePath)
            {
                await Send(HttpMethod.Delete, FormattableString.Invariant($"{path}/{(long)hook["id"]!}"), null, ct).ConfigureAwait(false);
            }
        }

        var request = new JsonObject
        {
            ["type"] = "forgejo",
            ["active"] = true,
            ["events"] = new JsonArray([.. events.Select(static name => JsonValue.Create(name))]),
            ["config"] = new JsonObject { ["url"] = address.AbsoluteUri, ["content_type"] = "json", ["secret"] = secret },
        };
        await Send(HttpMethod.Post, path, request, ct).ConfigureAwait(false);
    }

    private async Task<long> Open(ForgejoSeedIssue issue, CancellationToken ct)
    {
        var author = issue.Author ?? owner;
        if (author != owner)
        {
            await EnsureAccount(author, ct).ConfigureAwait(false);
        }

        var request = new JsonObject { ["title"] = issue.Title, ["body"] = issue.Body };
        return await Create(_repository + "/issues", request, "number", ct, author).ConfigureAwait(false);
    }

    private async Task Label(long issue, IReadOnlyList<string> names, Dictionary<string, long> known, CancellationToken ct)
    {
        var ids = new JsonArray();
        foreach (var name in names)
        {
            if (!known.TryGetValue(name, out var id))
            {
                id = await Create(_repository + "/labels", new JsonObject { ["name"] = name, ["color"] = "#ededed" }, "id", ct).ConfigureAwait(false);
                known.Add(name, id);
            }

            ids.Add((JsonNode)id);
        }

        var path = FormattableString.Invariant($"{_repository}/issues/{issue}/labels");
        await Send(HttpMethod.Put, path, new JsonObject { ["labels"] = ids }, ct).ConfigureAwait(false);
    }

    /// <summary>Reads the first 50 labels or issues; a repository that is being set up has no more.</summary>
    private async Task<Dictionary<string, long>> ReadIds(string path, string name, string id, CancellationToken ct)
    {
        var items = await Send(HttpMethod.Get, path + "?state=all&limit=50", null, ct).ConfigureAwait(false);
        var ids = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var item in items?.AsArray() ?? [])
        {
            ids[(string)item![name]!] = (long)item[id]!;
        }

        return ids;
    }

    private async Task<long> Create(string path, JsonObject body, string id, CancellationToken ct, string? sudo = null)
    {
        var created = await Send(HttpMethod.Post, path, body, ct, sudo: sudo).ConfigureAwait(false);
        return (long?)created?[id] ?? throw new ForgejoSeedingException("POST " + path, $"the answer has no {id}");
    }

    private async Task EnsureAccount(string name, CancellationToken ct)
    {
        if (await Send(HttpMethod.Get, "users/" + name, null, ct, tolerated: HttpStatusCode.NotFound).ConfigureAwait(false) is not null)
        {
            return;
        }

        var request = new JsonObject
        {
            ["username"] = name,
            ["email"] = name + "@example.invalid",
            ["password"] = RandomNumberGenerator.GetHexString(40),
            ["must_change_password"] = false,
        };
        await Send(HttpMethod.Post, "admin/users", request, ct).ConfigureAwait(false);
    }

    /// <summary>Sends a request and returns the answer, or <see langword="null"/> when the server answered with the tolerated status.</summary>
    private async Task<JsonNode?> Send(
        HttpMethod method, string path, JsonObject? body, CancellationToken ct, AuthenticationHeaderValue? authorization = null, string? sudo = null, HttpStatusCode? tolerated = null)
    {
        var description = $"{method} {path}";
        using var request = new HttpRequestMessage(method, new Uri(_api, path));
        request.Headers.Authorization = authorization ?? _administrator;
        if (sudo is not null)
        {
            request.Headers.Add("Sudo", sudo);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        try
        {
            using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
            if (response.StatusCode == tolerated)
            {
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new ForgejoSeedingException(description, FormattableString.Invariant($"status {(int)response.StatusCode}"));
            }

            return response.StatusCode == HttpStatusCode.NoContent
                ? new JsonObject()
                : JsonNode.Parse(await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException)
        {
            throw new ForgejoSeedingException(description, exception.GetType().Name);
        }
    }
}
