using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Authentik REST API whose listings carry secret material, as a real one does, and whose blueprint state changes as the tool applies.</summary>
internal sealed class FakeAuthentik
{
    /// <summary>The only token the instance accepts.</summary>
    internal const string Token = "fixture-token_value.1~2+3/4=";
    /// <summary>A secret that appears in raw provider objects and must never reach an output.</summary>
    internal const string ClientSecret = "raw-provider-client-secret";
    /// <summary>A secret that appears in raw blueprint instances and must never reach an output.</summary>
    internal const string Context = "raw-blueprint-context-secret";
    private readonly Dictionary<string, List<JsonObject>> lists = new(StringComparer.Ordinal);
    private readonly List<JsonObject> blueprints = [];
    private readonly Dictionary<string, string> outcomes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HttpStatusCode> refusals = new(StringComparer.Ordinal);

    /// <summary>Initializes an instance with a few declared, managed and live-only objects, and two custom blueprints that ended successfully.</summary>
    internal FakeAuthentik()
    {
        foreach (var kind in AuthentikKind.All)
        {
            lists[Key(kind)] = [];
        }

        Add("group", new JsonObject { ["pk"] = "g1", ["name"] = "ops-team", ["attributes"] = new JsonObject { ["note"] = ClientSecret } });
        Add("application", new JsonObject { ["pk"] = "a1", ["slug"] = "wiki", ["name"] = "Wiki" });
        Add("provider", new JsonObject { ["pk"] = 1, ["name"] = "wiki-provider", ["client_id"] = "wiki", ["client_secret"] = ClientSecret });
        Add("outpost", new JsonObject { ["pk"] = "o1", ["name"] = "Embedded Outpost", ["managed"] = "authentik.io/outposts/embedded", ["token_identifier"] = ClientSecret });
        Add("propertyMapping", new JsonObject { ["pk"] = "m1", ["name"] = "Default email scope", ["managed"] = "authentik.io/providers/oauth2/scope-email" });
        Add("brand", new JsonObject { ["pk"] = "b1", ["domain"] = "console.test" });
        AddBlueprint("custom/groups.yaml");
        AddBlueprint("custom/apps.yaml");
        AddBlueprint("system/bootstrap.yaml");
    }

    /// <summary>Gets or sets how many objects one page holds at most, so that tests exercise paging.</summary>
    internal int PageSize { get; set; } = 200;

    /// <summary>Gets or sets the username that <c>core/users/me/</c> reports.</summary>
    internal string ReportedUsername { get; set; } = "operator-example";

    /// <summary>Gets or sets the superuser flag that <c>core/users/me/</c> reports.</summary>
    internal bool ReportedSuperuser { get; set; } = true;

    /// <summary>Gets or sets a body that replaces the answer of <c>core/users/me/</c>.</summary>
    internal string? MeBody { get; set; }

    /// <summary>Gets or sets a status that replaces the answer of every authorized request.</summary>
    internal HttpStatusCode? OverrideStatus { get; set; }

    /// <summary>Gets or sets a body that replaces the answer of every authorized request.</summary>
    internal string? Override { get; set; }

    /// <summary>Gets or sets a value indicating whether every listing claims another page, however far the tool reads.</summary>
    internal bool Endless { get; set; }

    /// <summary>Gets or sets the pagination value that every listing reports as next.</summary>
    internal JsonNode? NextOverride { get; set; }

    /// <summary>Gets or sets a value indicating whether apply is acknowledged without changing the blueprint.</summary>
    internal bool IgnoreApply { get; set; }

    /// <summary>Gets or sets an action that runs when a request arrives, before the instance answers.</summary>
    internal Action? Before { get; set; }

    /// <summary>Gets or sets an exception that every request raises, as a dropped connection or a timeout would.</summary>
    internal Exception? Fault { get; set; }

    /// <summary>Gets or sets an exception that an apply request raises.</summary>
    internal Exception? ApplyFault { get; set; }

    /// <summary>Gets the requests that reached the instance, with the authorization header each carried.</summary>
    internal List<(string Method, string Path, string? Authorization)> Requests { get; } = [];

    /// <summary>Gets the paths of the blueprints that were applied.</summary>
    internal List<string> Applied { get; } = [];

    /// <summary>Adds a live object of a kind.</summary>
    internal void Add(string kindKey, JsonObject live) => lists[Key(AuthentikKind.All.First(kind => kind.Key == kindKey))].Add(live);

    /// <summary>Adds a blueprint instance whose last import ended in <paramref name="status"/>, and returns its identifier.</summary>
    internal string AddBlueprint(string path, string status = "successful", string? id = null)
    {
        id ??= Guid.NewGuid().ToString("D");
        blueprints.Add(new JsonObject { ["pk"] = id, ["name"] = path, ["path"] = path, ["status"] = status, ["context"] = new JsonObject { ["secret"] = Context } });
        return id;
    }

    /// <summary>Adds a blueprint instance exactly as given, so that tests can omit or corrupt members.</summary>
    internal void AddRawBlueprint(JsonObject instance) => blueprints.Add(instance);

    /// <summary>Makes an apply of the blueprint end in <paramref name="status"/>.</summary>
    internal void EndWith(string path, string status) => outcomes[path] = status;

    /// <summary>Makes an apply of the blueprint answer with <paramref name="status"/> instead of running.</summary>
    internal void Refuse(string path, HttpStatusCode status) => refusals[path] = status;

    /// <summary>Gets the status that the instance of a blueprint currently reports.</summary>
    internal string StatusOf(string path) => blueprints.First(blueprint => blueprint["path"]!.GetValue<string>() == path)["status"]!.GetValue<string>();

    /// <summary>Answers one request.</summary>
    internal HttpResponseMessage Handle(HttpRequestMessage request)
    {
        var uri = request.RequestUri!;
        var method = request.Method.Method;
        Requests.Add((method, uri.PathAndQuery, request.Headers.Authorization?.ToString()));
        Before?.Invoke();
        if (Fault is not null)
        {
            throw Fault;
        }

        if (request.Headers.Authorization?.ToString() != "Bearer " + Token)
        {
            return Reply(HttpStatusCode.Forbidden, """{"detail":"Token invalid/expired"}""");
        }

        if (method == "GET" && uri.AbsolutePath == "/api/v3/core/users/me/")
        {
            return Reply(HttpStatusCode.OK, MeBody ?? new JsonObject { ["user"] = new JsonObject { ["username"] = ReportedUsername, ["is_superuser"] = ReportedSuperuser } }.ToJsonString());
        }

        if (OverrideStatus is { } forced)
        {
            return Reply(forced, "{}");
        }

        if (Override is not null)
        {
            return Reply(HttpStatusCode.OK, Override);
        }

        var path = uri.AbsolutePath["/api/v3/".Length..];
        var query = HttpUtility.ParseQueryString(uri.Query);
        return (method, path.Split('/')) switch
        {
            ("GET", ["managed", "blueprints", ""]) => Reply(HttpStatusCode.OK, Page(blueprints, query).ToJsonString()),
            ("GET", ["managed", "blueprints", var id, ""]) => Reply(HttpStatusCode.OK, Find(id).ToJsonString()),
            ("POST", ["managed", "blueprints", var id, "apply", ""]) => Apply(Find(id)),
            ("GET", _) when lists.TryGetValue(path, out var objects) => Reply(HttpStatusCode.OK, Page(objects, query).ToJsonString()),
            _ => throw new InvalidOperationException("Unexpected request " + method + " " + path)
        };
    }

    private static string Key(AuthentikKind kind) => kind.Path.Split('?')[0];

    private JsonObject Find(string id) => blueprints.First(blueprint => blueprint["pk"]!.GetValue<string>() == id);

    private HttpResponseMessage Apply(JsonObject blueprint)
    {
        var path = blueprint["path"]!.GetValue<string>();
        Applied.Add(path);
        if (ApplyFault is not null)
        {
            throw ApplyFault;
        }

        if (refusals.TryGetValue(path, out var refused))
        {
            return Reply(refused, "{}");
        }

        if (!IgnoreApply)
        {
            blueprint["status"] = outcomes.GetValueOrDefault(path, "successful");
        }

        return Reply(HttpStatusCode.OK, blueprint.ToJsonString());
    }

    private JsonObject Page(List<JsonObject> items, System.Collections.Specialized.NameValueCollection query)
    {
        var page = int.Parse(query["page"] ?? "1", CultureInfo.InvariantCulture);
        var size = Math.Min(int.Parse(query["page_size"] ?? "200", CultureInfo.InvariantCulture), PageSize);
        var next = Endless || page * size < items.Count ? page + 1 : 0;
        return new JsonObject
        {
            ["pagination"] = new JsonObject { ["next"] = NextOverride?.DeepClone() ?? next, ["current"] = page },
            ["results"] = new JsonArray([.. items.Skip((page - 1) * size).Take(size).Select(static item => (JsonNode)item.DeepClone())])
        };
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
