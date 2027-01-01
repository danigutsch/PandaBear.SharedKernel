using System.Collections.Specialized;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Authentik user directory with groups, authenticator devices and recovery, whose state changes as the tool writes.</summary>
internal sealed class FakePeopleAuthentik
{
    /// <summary>The only token the instance accepts.</summary>
    public const string Token = "people-token_value.1~2+3/4=";
    /// <summary>The token of the non-superuser account <c>helper</c>, which the instance also accepts.</summary>
    public const string DelegateToken = "helper-token_value.1~2+3/4=";
    /// <summary>The set-password link that the instance mints, which must never reach an output.</summary>
    public const string Link = "https://auth.test/if/flow/recovery/?flow_token=SECRET-RECOVERY-TOKEN";
    /// <summary>A paper code value, which must never reach an output.</summary>
    public const string Code = "PAPERCODE-SECRET-1";
    private readonly List<JsonObject> users = [];
    private readonly Dictionary<string, string> groups = new(StringComparer.Ordinal);
    private readonly List<FakeDevice> devices = [];
    private long nextPk = 100;

    /// <summary>Initializes an instance whose token belongs to the superuser <c>root</c>, with the groups <c>family</c> and <c>admins</c>.</summary>
    public FakePeopleAuthentik()
    {
        AddGroup("family");
        AddGroup("admins");
        AddGroup("archive");
        Me = AddUser("root", "Root", "root@example.test", [], superuser: true, password: true);
    }

    /// <summary>Gets or sets the username that <c>core/users/me/</c> reports instead of the one the token belongs to.</summary>
    public string? ReportedUsername { get; set; }

    /// <summary>Gets or sets the superuser flag that <c>core/users/me/</c> reports instead of the one the token belongs to.</summary>
    public bool? ReportedSuperuser { get; set; }

    /// <summary>Gets the key of the account that owns the token.</summary>
    public long Me { get; }

    /// <summary>Gets or sets how many objects one page holds at most.</summary>
    public int PageSize { get; set; } = 200;

    /// <summary>Gets or sets the status of the email call, a refusal by default because no mail is configured.</summary>
    public HttpStatusCode EmailStatus { get; set; } = HttpStatusCode.BadRequest;

    /// <summary>Gets or sets the status of the mint call.</summary>
    public HttpStatusCode MintStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets or sets a body that replaces the answer of the mint call.</summary>
    public string? MintBody { get; set; }

    /// <summary>Gets or sets a value indicating whether changes are acknowledged and not applied.</summary>
    public bool IgnoreWrites { get; set; }

    /// <summary>Gets or sets a value indicating whether a per-class device listing reports another owner than the one asked for.</summary>
    public bool WrongOwner { get; set; }

    /// <summary>Gets or sets a value indicating whether a device delete is acknowledged and not applied.</summary>
    public bool IgnoreDeletes { get; set; }

    /// <summary>Gets or sets a value indicating whether a paper-code device names its owner by key only.</summary>
    public bool FlatStaticOwner { get; set; }

    /// <summary>Gets or sets a status that replaces the answer of every authorized request.</summary>
    public HttpStatusCode? OverrideStatus { get; set; }

    /// <summary>Gets or sets an exception that every request raises.</summary>
    public Exception? Fault { get; set; }

    /// <summary>Gets the answers that replace the normal one, keyed by the method and the path without its query, such as <c>GET core/users</c>.</summary>
    public Dictionary<string, string> Overrides { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the requests that reached the instance.</summary>
    public List<(string Method, string Path, string? Authorization)> Requests { get; } = [];

    /// <summary>Gets the requests that changed something.</summary>
    public IEnumerable<string> Writes => Requests.Where(static r => r.Method != "GET").Select(static r => r.Method + " " + r.Path);

    /// <summary>Adds a group and returns its identifier.</summary>
    public string AddGroup(string name) => groups[name] = "g-" + name;

    /// <summary>Makes the instance stop listing a group, as if it had been deleted while members still referred to it.</summary>
    public void ForgetGroup(string name) => groups.Remove(name);

    /// <summary>Makes the instance stop listing a user, while its devices remain.</summary>
    public void ForgetUser(string username) => users.Remove(User(username));

    /// <summary>Adds a user and returns its key.</summary>
    public long AddUser(string username, string name, string email, string[] memberOf, bool active = true, bool superuser = false, bool password = true)
    {
        var pk = nextPk++;
        users.Add(new JsonObject
        {
            ["pk"] = pk,
            ["username"] = username,
            ["name"] = name,
            ["email"] = email,
            ["is_active"] = active,
            ["is_superuser"] = superuser,
            ["password_change_date"] = password ? "2026-01-01T00:00:00Z" : null,
            ["groups_obj"] = new JsonArray([.. memberOf.Select(group => (JsonNode)new JsonObject { ["pk"] = groups[group], ["name"] = group })])
        });
        return pk;
    }

    /// <summary>Adds a device of a class and returns its key.</summary>
    public string AddDevice(string endpoint, string owner, string name = "device", bool confirmed = true, string[]? codes = null, string? modelName = null)
    {
        var pk = (devices.Count + 1).ToString(CultureInfo.InvariantCulture);
        devices.Add(new(endpoint, pk, UserKey(owner), owner, name, confirmed, codes ?? [], modelName ?? $"authentik_stages_authenticator_{endpoint}.{endpoint}device"));
        return pk;
    }

    /// <summary>Gets the key of a user.</summary>
    public long UserKey(string username) => users.First(user => user["username"]!.GetValue<string>() == username)["pk"]!.GetValue<long>();

    /// <summary>Gets a user as the instance holds it.</summary>
    public JsonObject User(string username) => users.First(user => user["username"]!.GetValue<string>() == username);

    /// <summary>Gets the group names of a user.</summary>
    public string[] GroupsOf(string username) => [.. User(username)["groups_obj"]!.AsArray().Select(static group => group!["name"]!.GetValue<string>()).Order(StringComparer.Ordinal)];

    /// <summary>Gets the keys of the devices of a user.</summary>
    public string[] DevicesOf(string username) => [.. devices.Where(device => device.Owner == UserKey(username)).Select(static device => device.Pk)];

    /// <summary>Gets a value indicating whether a user exists.</summary>
    public bool Has(string username) => users.Any(user => user["username"]!.GetValue<string>() == username);

    /// <summary>Answers one request.</summary>
    public HttpResponseMessage Handle(HttpRequestMessage request)
    {
        var uri = request.RequestUri!;
        var method = request.Method.Method;
        Requests.Add((method, uri.PathAndQuery, request.Headers.Authorization?.ToString()));
        if (Fault is not null)
        {
            throw Fault;
        }

        var caller = request.Headers.Authorization?.ToString();
        if (caller is not (("Bearer " + Token) or ("Bearer " + DelegateToken)))
        {
            return Reply(HttpStatusCode.Forbidden, """{"detail":"Token invalid/expired"}""");
        }

        if (method == "GET" && uri.AbsolutePath == "/api/v3/core/users/me/")
        {
            return Caller(root: caller == "Bearer " + Token);
        }

        if (OverrideStatus is { } forced)
        {
            return Reply(forced, "{}");
        }

        var path = uri.AbsolutePath["/api/v3/".Length..].TrimEnd('/');
        return Overrides.TryGetValue(method + " " + path, out var raw)
            ? Reply(HttpStatusCode.OK, raw)
            : Route(request, method, path);
    }

    private HttpResponseMessage Caller(bool root) =>
        Reply(HttpStatusCode.OK, new JsonObject { ["user"] = new JsonObject { ["pk"] = root ? Me : 0, ["username"] = ReportedUsername ?? (root ? "operator-example" : "helper"), ["is_superuser"] = ReportedSuperuser ?? root } }.ToJsonString());

    private HttpResponseMessage Route(HttpRequestMessage request, string method, string path)
    {
        var body = request.Content is null ? null : JsonNode.Parse(request.Content.ReadAsStringAsync().GetAwaiter().GetResult()) as JsonObject;
        var query = HttpUtility.ParseQueryString(request.RequestUri!.Query);
        return (method, path.Split('/')) switch
        {
            ("GET", ["core", "users", "me"]) => Reply(HttpStatusCode.OK, new JsonObject { ["user"] = new JsonObject { ["pk"] = Me } }.ToJsonString()),
            ("GET", ["core", "users"]) => Reply(HttpStatusCode.OK, Page(users, query).ToJsonString()),
            ("GET", ["core", "groups"]) => Reply(HttpStatusCode.OK, Page([.. groups.Select(static pair => new JsonObject { ["pk"] = pair.Value, ["name"] = pair.Key })], query).ToJsonString()),
            ("POST", ["core", "users"]) => Create(body!),
            ("PATCH", ["core", "users", var pk]) => Patch(pk, body!),
            ("POST", ["core", "groups", var group, var action]) => Membership(group, action, body!),
            ("POST", ["core", "users", _, "recovery_email"]) => EmailStatus == HttpStatusCode.OK ? Reply(HttpStatusCode.OK, "{}") : Reply(EmailStatus, """{"detail":"no mail"}"""),
            ("POST", ["core", "users", _, "recovery"]) => MintBody is not null ? Reply(MintStatus, MintBody) : MintStatus == HttpStatusCode.OK ? Reply(HttpStatusCode.OK, new JsonObject { ["link"] = Link }.ToJsonString()) : Reply(MintStatus, "{}"),
            ("GET", ["authenticators", "admin", "all"]) => Reply(HttpStatusCode.OK, new JsonArray([.. Owned(query).Select(static device => (JsonNode)device.Summary())]).ToJsonString()),
            ("GET", ["authenticators", "admin", var endpoint]) => Reply(HttpStatusCode.OK, Page([.. devices.Where(device => device.Endpoint == endpoint && Matches(device, query)).Select(device => device.Detail(WrongOwner ? Me : device.Owner, nested: endpoint == "webauthn", codes: false))], query).ToJsonString()),
            ("GET", ["authenticators", "admin", var endpoint, var pk]) => Reply(HttpStatusCode.OK, devices.First(device => device.Endpoint == endpoint && device.Pk == pk).Detail(devices.First(device => device.Endpoint == endpoint && device.Pk == pk).Owner, nested: !FlatStaticOwner, codes: true).ToJsonString()),
            ("DELETE", ["authenticators", "admin", var endpoint, var pk]) => Delete(endpoint, pk),
            _ => throw new InvalidOperationException("Unexpected request " + method + " " + path)
        };
    }

    private IEnumerable<FakeDevice> Owned(NameValueCollection query) => devices.Where(device => Matches(device, query));

    private static bool Matches(FakeDevice device, NameValueCollection query) => query["user"] is not { } user || user == device.Owner.ToString(CultureInfo.InvariantCulture);

    private HttpResponseMessage Create(JsonObject body)
    {
        var pk = AddUser(body["username"]!.GetValue<string>(), body["name"]!.GetValue<string>(), body["email"]!.GetValue<string>(), [], body["is_active"]!.GetValue<bool>(), password: false);
        User(body["username"]!.GetValue<string>())["path"] = body["path"]!.GetValue<string>();
        return Reply(HttpStatusCode.Created, new JsonObject { ["pk"] = pk }.ToJsonString());
    }

    private HttpResponseMessage Patch(string pk, JsonObject body)
    {
        var user = users.First(candidate => candidate["pk"]!.GetValue<long>().ToString(CultureInfo.InvariantCulture) == pk);
        if (!IgnoreWrites)
        {
            foreach (var (key, value) in body)
            {
                user[key] = value?.DeepClone();
            }
        }

        return Reply(HttpStatusCode.OK, "{}");
    }

    private HttpResponseMessage Membership(string group, string action, JsonObject body)
    {
        var user = users.First(candidate => candidate["pk"]!.GetValue<long>() == body["pk"]!.GetValue<long>());
        var name = groups.First(pair => pair.Value == group).Key;
        var members = user["groups_obj"]!.AsArray();
        if (IgnoreWrites)
        {
            return Reply(HttpStatusCode.NoContent, string.Empty);
        }

        var existing = members.FirstOrDefault(member => member!["name"]!.GetValue<string>() == name);
        if (action == "add_user" && existing is null)
        {
            members.Add(new JsonObject { ["pk"] = group, ["name"] = name });
        }
        else if (action == "remove_user" && existing is not null)
        {
            members.Remove(existing);
        }

        return Reply(HttpStatusCode.NoContent, string.Empty);
    }

    private HttpResponseMessage Delete(string endpoint, string pk)
    {
        if (!IgnoreDeletes)
        {
            devices.RemoveAll(device => device.Endpoint == endpoint && device.Pk == pk);
        }

        return Reply(HttpStatusCode.NoContent, string.Empty);
    }

    private JsonObject Page(List<JsonObject> items, NameValueCollection query)
    {
        var page = int.Parse(query["page"] ?? "1", CultureInfo.InvariantCulture);
        var size = Math.Min(int.Parse(query["page_size"] ?? "200", CultureInfo.InvariantCulture), PageSize);
        return new JsonObject
        {
            ["pagination"] = new JsonObject { ["next"] = page * size < items.Count ? page + 1 : 0, ["current"] = page },
            ["results"] = new JsonArray([.. items.Skip((page - 1) * size).Take(size).Select(static item => (JsonNode)item.DeepClone())])
        };
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
