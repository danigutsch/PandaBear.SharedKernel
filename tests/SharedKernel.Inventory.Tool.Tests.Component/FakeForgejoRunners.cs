using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The Actions runner part of <see cref="FakeForgejo"/>: runner rows per owner, registration tokens, temporary user tokens, jobs and repositories with Actions.</summary>
internal sealed class FakeForgejoRunners
{
    private readonly List<JsonObject> rows = [];
    private readonly Dictionary<long, (string User, string Secret)> temporary = [];
    private long next = 1;

    /// <summary>Gets the runner rows as the instance reports them, each with the owner scope under <c>scope</c>.</summary>
    internal List<JsonObject> Rows => rows;

    /// <summary>Gets the jobs the instance reports as waiting or running. An empty list is answered as JSON <c>null</c>, as Forgejo does.</summary>
    internal List<JsonObject> Jobs { get; } = [];

    /// <summary>Gets the repositories that the search lists, with whether Actions is on.</summary>
    internal Dictionary<string, bool> Repositories { get; } = new(StringComparer.OrdinalIgnoreCase) { ["acme/widgets"] = true, ["acme/scratch"] = false };

    /// <summary>Gets the registration tokens that were issued and not replaced.</summary>
    internal List<string> LiveTokens => [.. rows.Select(static row => row["token"]!.GetValue<string>())];

    /// <summary>Gets the temporary user tokens that exist now.</summary>
    internal int TemporaryTokens => temporary.Count;

    /// <summary>Gets every temporary token secret that was ever issued.</summary>
    internal List<string> IssuedSecrets { get; } = [];

    /// <summary>Gets or sets a value indicating whether a registration is answered without a token.</summary>
    internal bool OmitToken { get; set; }

    /// <summary>Gets or sets a value indicating whether the search keeps answering its first page whatever page is asked for.</summary>
    internal bool IgnorePage { get; set; }

    /// <summary>Gets or sets a body that replaces the answer to a registration, such as a malformed document.</summary>
    internal string? RegisterAnswer { get; set; }

    /// <summary>Gets or sets a body that replaces the answer to the creation of a temporary token.</summary>
    internal string? TokenAnswer { get; set; }

    /// <summary>Gets or sets a value indicating whether every page of the search lists repositories that no earlier page listed.</summary>
    internal bool Endless { get; set; }

    /// <summary>Gets or sets an action that runs when a registration is answered, such as creating the output file.</summary>
    internal Action? OnRegister { get; set; }

    /// <summary>Gets or sets a body that replaces the labels of every runner row, such as a malformed value.</summary>
    internal JsonNode? Labels { get; set; }

    /// <summary>Adds a runner row to an owner scope such as <c>org:acme</c> or <c>user:dave</c>.</summary>
    internal JsonObject AddRunner(string scope, string name, string status = "idle", params string[] labels)
    {
        var id = next++;
        var row = new JsonObject
        {
            ["id"] = id,
            ["uuid"] = Uuid(id),
            ["name"] = name,
            ["status"] = status,
            ["version"] = "v9.9.9",
            ["scope"] = scope,
            ["labels"] = labels.Length == 0 ? null : new JsonArray([.. labels.Select(static label => (JsonNode)label)]),
            ["token"] = "registration-token-" + id
        };
        rows.Add(row);
        return row;
    }

    /// <summary>Adds a job as the instance lists it.</summary>
    internal void AddJob(string status, string name, int run = 1, int repository = 3) => Jobs.Add(new JsonObject { ["status"] = status, ["name"] = name, ["run_id"] = run, ["repo_id"] = repository });

    /// <summary>Returns the runner rows of one scope that carry the name.</summary>
    internal IEnumerable<JsonObject> Named(string scope, string name) => rows.Where(row => row["scope"]!.GetValue<string>() == scope && row["name"]!.GetValue<string>() == name);

    /// <summary>Returns whether the path is one of the runner endpoints that <see cref="Handle"/> answers.</summary>
    internal static bool Owns(string[] segments)
        => segments is ["orgs", _, "actions", "runners", ..] or ["user", "actions", "runners", ..] or ["repos", _, _, "actions", "runners"] or ["admin", "actions", "runners", "jobs"]
            or ["repos", "search"] or ["admin", "users", _, "tokens", ..];

    /// <summary>Answers a runner request.</summary>
    internal HttpResponseMessage Handle(string method, string[] segments, string query, string? body, string? authorization)
    {
        var secret = authorization?["token ".Length..];
        var asUser = temporary.Values.FirstOrDefault(entry => entry.Secret == secret).User;
        return segments switch
        {
            ["orgs", var org, "actions", "runners"] => asUser is not null ? Reply(HttpStatusCode.Forbidden, "{}") : Scope($"org:{org}", method, body, query),
            ["orgs", var org, "actions", "runners", var id] when method == "DELETE" => Delete($"org:{org}", id),
            ["user", "actions", "runners"] => asUser is null ? Reply(HttpStatusCode.Forbidden, "{}") : Scope($"user:{asUser}", method, body, query),
            ["user", "actions", "runners", var id] when method == "DELETE" => asUser is null ? Reply(HttpStatusCode.Forbidden, "{}") : Delete($"user:{asUser}", id),
            ["repos", var owner, _, "actions", "runners"] => Visible(owner),
            ["admin", "actions", "runners", "jobs"] => Reply(HttpStatusCode.OK, Jobs.Count == 0 ? "null" : new JsonArray([.. Jobs.Select(static job => (JsonNode)job.DeepClone())]).ToJsonString()),
            ["admin", "users", var login, "tokens"] when method == "POST" => asUser is not null ? Reply(HttpStatusCode.Forbidden, "{}") : Issue(login),
            ["admin", "users", _, "tokens", var id] when method == "DELETE" => Revoke(id),
            ["repos", "search"] => Search(query),
            _ => throw new InvalidOperationException("Unexpected runner request " + method + " " + string.Join('/', segments))
        };
    }

    private static string Uuid(long id) => $"00000000-0000-4000-8000-{id:D12}";

    private HttpResponseMessage Scope(string scope, string method, string? body, string query)
    {
        if (method == "GET")
        {
            return Reply(HttpStatusCode.OK, query.Contains("page=1", StringComparison.Ordinal) ? new JsonArray([.. Rows.Where(row => row["scope"]!.GetValue<string>() == scope).Select(Present)]).ToJsonString() : "[]");
        }

        var row = AddRunner(scope, JsonNode.Parse(body!)!["name"]!.GetValue<string>());
        OnRegister?.Invoke();
        if (RegisterAnswer is not null)
        {
            return Reply(HttpStatusCode.Created, RegisterAnswer);
        }

        var answer = new JsonObject { ["id"] = row["id"]!.DeepClone(), ["uuid"] = row["uuid"]!.DeepClone() };
        if (!OmitToken)
        {
            answer["token"] = row["token"]!.DeepClone();
        }

        return Reply(HttpStatusCode.Created, answer.ToJsonString());
    }

    private JsonNode Present(JsonObject row)
    {
        var shown = new JsonObject();
        foreach (var (field, value) in row.Where(static pair => pair.Key is not ("token" or "scope")))
        {
            shown[field] = value?.DeepClone();
        }

        if (Labels is not null)
        {
            shown["labels"] = Labels.DeepClone();
        }

        return shown;
    }

    private HttpResponseMessage Delete(string scope, string id)
    {
        var gone = rows.RemoveAll(row => row["scope"]!.GetValue<string>() == scope && row["id"]!.ToString() == id);
        return Reply(gone == 0 ? HttpStatusCode.NotFound : HttpStatusCode.NoContent, string.Empty);
    }

    private HttpResponseMessage Visible(string owner)
        => Reply(HttpStatusCode.OK, new JsonArray([.. rows.Where(row => row["scope"]!.GetValue<string>() is var scope && (scope == $"org:{owner}" || scope == $"user:{owner}")).Select(Present)]).ToJsonString());

    private HttpResponseMessage Issue(string login)
    {
        var id = next++;
        var secret = "temporary-user-token-" + id;
        temporary[id] = (login, secret);
        IssuedSecrets.Add(secret);
        if (TokenAnswer is not null)
        {
            return Reply(HttpStatusCode.Created, TokenAnswer);
        }

        return Reply(HttpStatusCode.Created, new JsonObject { ["id"] = id, ["name"] = "runner-register", ["sha1"] = secret }.ToJsonString());
    }

    private HttpResponseMessage Revoke(string id) => Reply(temporary.Remove(long.Parse(id, System.Globalization.CultureInfo.InvariantCulture)) ? HttpStatusCode.NoContent : HttpStatusCode.NotFound, string.Empty);

    private HttpResponseMessage Search(string query)
    {
        if (Endless)
        {
            var number = query[(query.IndexOf("page=", StringComparison.Ordinal) + "page=".Length)..];
            return Reply(HttpStatusCode.OK, new JsonObject { ["data"] = new JsonArray(new JsonObject { ["full_name"] = "acme/page" + number, ["has_actions"] = false }) }.ToJsonString());
        }

        var page = query.Contains("page=1", StringComparison.Ordinal) || IgnorePage;
        var data = page ? new JsonArray([.. Repositories.Select(static pair => (JsonNode)new JsonObject { ["full_name"] = pair.Key, ["has_actions"] = pair.Value })]) : [];
        return Reply(HttpStatusCode.OK, new JsonObject { ["ok"] = true, ["data"] = data }.ToJsonString());
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string json) => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
