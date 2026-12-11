using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Forgejo REST API whose state changes as the tool writes, with injectable failures and ignored writes.</summary>
internal sealed class FakeForgejo
{
    /// <summary>The only token the instance accepts.</summary>
    internal const string Token = "fixture-token-value";
    /// <summary>The token of the non-administrator account <c>delegate-example</c>, which the instance also accepts.</summary>
    internal const string DelegateToken = "delegate-token-value";
    /// <summary>The context that the repository has reported.</summary>
    internal const string Reported = "ci / build (pull_request)";
    /// <summary>Gets or sets the identifier that the organization's team reports.</summary>
    internal long TeamId { get; set; } = 7;

    private readonly Dictionary<string, JsonObject> repositories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<JsonObject>> rules = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string[]> pulls = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<JsonObject>> merges = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<JsonObject>> keys = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Method, string Fragment, HttpStatusCode Status)> failures = [];
    private readonly List<(string Fragment, string Json)> replacements = [];

    /// <summary>Initializes an instance with one organization, two repositories, three accounts and one undeclared owner.</summary>
    internal FakeForgejo()
    {
        Organizations = ["acme"];
        Accounts = ["alice", "bob", "dave"];
        Owners = ["dave"];
        AddRepository("acme/widgets", reported: [Reported]);
        AddRepository("acme/scratch", reported: null);
    }

    /// <summary>Gets or sets the organizations that the instance lists.</summary>
    internal List<string> Organizations { get; set; }

    /// <summary>Gets the Actions runner endpoints of the instance.</summary>
    internal FakeForgejoRunners Runners { get; } = new();

    /// <summary>Gets or sets the logins that exist on the instance.</summary>
    internal List<string> Accounts { get; set; }

    /// <summary>Gets or sets the logins in the Owners team.</summary>
    internal List<string> Owners { get; set; }

    /// <summary>Gets or sets the name of the team the API lists.</summary>
    internal string TeamName { get; set; } = "Owners";

    /// <summary>Gets or sets a value indicating whether writes are acknowledged but have no effect.</summary>
    internal bool IgnoreWrites { get; set; }

    /// <summary>Gets or sets a body that replaces the answer of every request, such as a malformed document.</summary>
    internal string? Override { get; set; }

    /// <summary>Gets or sets a status that replaces the answer of every request.</summary>
    internal HttpStatusCode? OverrideStatus { get; set; }

    /// <summary>Gets or sets the login that <c>GET user</c> reports instead of the one the token belongs to.</summary>
    internal string? ReportedLogin { get; set; }

    /// <summary>Gets or sets the administrator flag that <c>GET user</c> reports instead of the one the token belongs to.</summary>
    internal bool? ReportedAdmin { get; set; }

    /// <summary>Gets or sets a body that replaces the answer of <c>GET user</c>.</summary>
    internal string? UserBody { get; set; }

    /// <summary>Gets the requests that reached the instance, with the token header each carried.</summary>
    internal List<(string Method, string Path, string? Body, string? Authorization)> Requests { get; } = [];

    /// <summary>Gets the requests that changed state.</summary>
    internal IEnumerable<(string Method, string Path, string? Body, string? Authorization)> Writes => Requests.Where(static r => r.Method != "GET");

    /// <summary>Adds a repository, with the contexts that its latest pull request reported, or no pull request when <paramref name="reported"/> is null.</summary>
    internal void AddRepository(string fullName, string[]? reported, string branch = "main")
    {
        repositories[fullName] = new JsonObject { ["full_name"] = fullName, ["default_branch"] = branch, ["default_delete_branch_after_merge"] = false };
        rules[fullName] = [];
        pulls[fullName] = reported ?? [];
        Pulled[fullName] = reported is not null;
    }

    /// <summary>Gets which repositories have a pull request.</summary>
    internal Dictionary<string, bool> Pulled { get; } = new(StringComparer.Ordinal);

    /// <summary>Removes every repository, so the listing is empty.</summary>
    internal void ClearRepositories() => repositories.Clear();

    /// <summary>Returns the repository object, which tests can edit to change the live setting.</summary>
    internal JsonObject Repository(string fullName) => repositories[fullName];

    /// <summary>Gets the live rules of a repository.</summary>
    internal List<JsonObject> Rules(string fullName) => rules[fullName];

    /// <summary>Adds a live rule as the instance reports it, optionally with the time it was created.</summary>
    internal void AddRule(string fullName, string branch, int approvals = 1, string[]? contexts = null, string? createdAt = null)
    {
        var rule = RuleObject(branch, new JsonObject { ["required_approvals"] = approvals, ["status_check_contexts"] = new JsonArray([.. (contexts ?? [Reported]).Select(static c => (JsonNode)c)]) });
        if (createdAt is not null)
        {
            rule["created_at"] = createdAt;
        }

        rules[fullName].Add(rule);
    }

    /// <summary>Adds a closed pull request, merged at <paramref name="mergedAt"/> or closed unmerged when that is null, whose head commit carries the statuses.</summary>
    internal void AddMerge(string fullName, int number, string? mergedAt, string sha, params JsonObject[] statuses)
    {
        if (!merges.TryGetValue(fullName, out var list))
        {
            merges[fullName] = list = [];
        }

        list.Add(new JsonObject { ["number"] = number, ["merged_at"] = mergedAt, ["head"] = new JsonObject { ["sha"] = sha }, ["statuses"] = new JsonArray([.. statuses.Select(static s => (JsonNode)s)]) });
    }

    /// <summary>Builds one commit status as the instance reports it.</summary>
    internal static JsonObject Status(string context, string state, string createdAt) => new() { ["context"] = context, ["status"] = state, ["created_at"] = createdAt };

    /// <summary>Gives an account an SSH key that the instance reports as stored.</summary>
    internal void AddKey(string login, string key)
    {
        if (!keys.TryGetValue(login, out var list))
        {
            keys[login] = list = [];
        }

        list.Add(new JsonObject { ["id"] = list.Count + 1, ["key"] = key, ["title"] = "existing" });
    }

    /// <summary>Returns the keys that an account holds.</summary>
    internal IEnumerable<string> KeysOf(string login) => keys.TryGetValue(login, out var list) ? list.Select(static k => k["key"]!.GetValue<string>()) : [];

    /// <summary>Returns the titles that an account's keys were stored under.</summary>
    internal IEnumerable<string> KeyTitles(string login) => keys.TryGetValue(login, out var list) ? list.Select(static k => k["title"]!.GetValue<string>()) : [];

    /// <summary>Makes the next request whose method and path match fail with the status.</summary>
    internal void Fail(string method, string fragment, HttpStatusCode status) => failures.Add((method, fragment, status));

    /// <summary>Makes every read whose path contains <paramref name="fragment"/> answer with <paramref name="json"/>.</summary>
    internal void Replace(string fragment, string json) => replacements.Insert(0, (fragment, json));

    /// <summary>Answers one request.</summary>
    internal HttpResponseMessage Handle(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath["/api/v1/".Length..];
        var body = request.Content?.ReadAsStringAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        var method = request.Method.Method;
        Requests.Add((method, request.RequestUri.PathAndQuery, body, request.Headers.Authorization?.ToString()));
        var caller = request.Headers.Authorization?.ToString();
        if (caller is not (("token " + Token) or ("token " + DelegateToken)) && !Runners.IssuedSecrets.Any(secret => caller == "token " + secret))
        {
            return Reply(HttpStatusCode.Unauthorized, "{}");
        }

        if (method == "GET" && path == "user" && caller is ("token " + Token) or ("token " + DelegateToken))
        {
            var admin = caller == "token " + Token;
            return Reply(HttpStatusCode.OK, UserBody ?? new JsonObject { ["login"] = ReportedLogin ?? (admin ? "operator-example" : "delegate-example"), ["is_admin"] = ReportedAdmin ?? admin }.ToJsonString());
        }

        if (failures.FindIndex(f => f.Method == method && request.RequestUri.PathAndQuery.Contains(f.Fragment, StringComparison.Ordinal)) is >= 0 and var failed)
        {
            var status = failures[failed].Status;
            failures.RemoveAt(failed);
            return Reply(status, "{}");
        }

        if (OverrideStatus is { } forced)
        {
            return Reply(forced, "{}");
        }

        if (method == "GET" && replacements.FirstOrDefault(r => path.Contains(r.Fragment, StringComparison.Ordinal)) is { Fragment: not null } replaced)
        {
            return Reply(HttpStatusCode.OK, Paging(request.RequestUri.Query).Page > 1 ? "[]" : replaced.Json);
        }

        if (Override is not null)
        {
            return Reply(HttpStatusCode.OK, Override);
        }

        if (FakeForgejoRunners.Owns(path.Split('/')))
        {
            return Runners.Handle(method, path.Split('/'), request.RequestUri.Query, body, request.Headers.Authorization?.ToString());
        }

        var segments = path.Split('/');
        return method == "GET" ? Read(segments, request.RequestUri.Query) : Write(method, segments, body);
    }

    private HttpResponseMessage Read(string[] segments, string query)
    {
        var (limit, page) = Paging(query);
        JsonNode result = segments switch
        {
            ["admin", "orgs"] => Page(Organizations.Select(static name => new JsonObject { ["username"] = name }), limit, page),
            ["admin", "users"] => Page(Accounts.Select(static name => new JsonObject { ["login"] = name, ["username"] = name }), limit, page),
            ["orgs", var org, "repos"] => Page(repositories.Where(r => r.Key.StartsWith(org + "/", StringComparison.Ordinal)).Select(static r => r.Value.DeepClone()), limit, page),
            ["users", _, "repos"] => new JsonArray(),
            ["orgs", _, "teams"] => Page([new JsonObject { ["id"] = TeamId, ["name"] = TeamName }], limit, page),
            ["teams", _, "members"] => Page(Owners.Select(static name => new JsonObject { ["login"] = name }), limit, page),
            ["repos", var owner, var name, "branch_protections"] => new JsonArray([.. rules[$"{owner}/{name}"].Select(static r => r.DeepClone())]),
            ["users", var login, "keys"] => Page((keys.TryGetValue(login, out var held) ? held : []).Select(static k => (JsonNode)k), limit, page),
            ["repos", var owner, var name, "pulls"] => query.Contains("state=closed", StringComparison.Ordinal) && merges.TryGetValue($"{owner}/{name}", out var closed)
                ? new JsonArray([.. closed.Select(static m => (JsonNode)m.DeepClone())])
                : Pulls($"{owner}/{name}"),
            ["repos", var owner, var name, "commits", var sha, "statuses"] => merges.GetValueOrDefault($"{owner}/{name}")?.FirstOrDefault(m => m["head"]!["sha"]!.GetValue<string>() == sha) is { } merged
                ? Page(merged["statuses"]!.AsArray().Select(static s => s!), limit, page)
                : new JsonArray([.. pulls[$"{owner}/{name}"].Select(static c => (JsonNode)new JsonObject { ["context"] = c, ["status"] = "success" })]),
            _ => throw new InvalidOperationException("Unexpected read " + string.Join('/', segments))
        };
        return Reply(HttpStatusCode.OK, result.ToJsonString());
    }

    private HttpResponseMessage Write(string method, string[] segments, string? body)
    {
        var data = body is null ? new JsonObject() : JsonNode.Parse(body)!.AsObject();
        switch (segments)
        {
            case ["repos", var owner, var name, "branch_protections"] when method == "POST":
                if (!IgnoreWrites)
                {
                    rules[$"{owner}/{name}"].Add(RuleObject(data["rule_name"]!.GetValue<string>(), data));
                }

                return Reply(HttpStatusCode.Created, "{}");
            case ["repos", var owner, var name, "branch_protections", var rule] when method == "PATCH":
                if (!IgnoreWrites)
                {
                    var live = rules[$"{owner}/{name}"].First(r => r["rule_name"]!.GetValue<string>() == rule);
                    foreach (var (field, value) in data)
                    {
                        live[field] = value?.DeepClone();
                    }
                }

                return Reply(HttpStatusCode.OK, "{}");
            case ["repos", var owner, var name] when method == "PATCH":
                if (!IgnoreWrites)
                {
                    repositories[$"{owner}/{name}"]["default_delete_branch_after_merge"] = data["default_delete_branch_after_merge"]!.DeepClone();
                }

                return Reply(HttpStatusCode.OK, "{}");
            case ["admin", "users", var login, "keys"] when method == "POST":
                return AddKeyTo(login, data);
            case ["teams", _, "members", var login] when method == "PUT":
                if (!IgnoreWrites)
                {
                    Owners.Add(login);
                }

                return Reply(HttpStatusCode.NoContent, string.Empty);
            default:
                throw new InvalidOperationException("Unexpected write " + method + " " + string.Join('/', segments));
        }
    }

    private HttpResponseMessage AddKeyTo(string login, JsonObject data)
    {
        var blob = string.Join(' ', data["key"]!.GetValue<string>().Split(' ').Take(2));
        if (!Accounts.Contains(login, StringComparer.OrdinalIgnoreCase))
        {
            return Reply(HttpStatusCode.NotFound, "{}");
        }

        if (keys.Values.SelectMany(static list => list).Any(k => string.Join(' ', k["key"]!.GetValue<string>().Split(' ').Take(2)) == blob))
        {
            return Reply(HttpStatusCode.UnprocessableEntity, "{}");
        }

        if (!IgnoreWrites)
        {
            if (!keys.TryGetValue(login, out var list))
            {
                keys[login] = list = [];
            }

            list.Add(new JsonObject { ["id"] = list.Count + 1, ["key"] = data["key"]!.GetValue<string>(), ["title"] = data["title"]!.GetValue<string>() });
        }

        return Reply(HttpStatusCode.Created, "{}");
    }

    private JsonArray Pulls(string repository)
        => Pulled[repository] ? new JsonArray(new JsonObject { ["head"] = new JsonObject { ["sha"] = "abc123" } }) : [];

    private static JsonObject RuleObject(string name, JsonObject fields)
    {
        var rule = new JsonObject
        {
            ["rule_name"] = name,
            ["branch_name"] = name,
            ["enable_push"] = false,
            ["enable_status_check"] = true,
            ["status_check_contexts"] = new JsonArray(),
            ["required_approvals"] = 0,
            ["apply_to_admins"] = true,
            ["block_on_outdated_branch"] = false,
            ["dismiss_stale_approvals"] = true,
            ["block_on_rejected_reviews"] = true,
            ["require_signed_commits"] = false,
            ["enable_merge_whitelist"] = true
        };
        foreach (var (field, value) in fields)
        {
            rule[field] = value?.DeepClone();
        }

        return rule;
    }

    private static JsonArray Page(IEnumerable<JsonNode> items, int limit, int page) => new([.. items.Skip((page - 1) * limit).Take(limit).Select(static item => item.DeepClone())]);

    private static (int Limit, int Page) Paging(string query)
    {
        var values = query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries).Select(static pair => pair.Split('=')).Where(static pair => pair.Length == 2).ToDictionary(static pair => pair[0], static pair => pair[1]);
        return (values.TryGetValue("limit", out var limit) ? int.Parse(limit, System.Globalization.CultureInfo.InvariantCulture) : 50,
            values.TryGetValue("page", out var page) ? int.Parse(page, System.Globalization.CultureInfo.InvariantCulture) : 1);
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
