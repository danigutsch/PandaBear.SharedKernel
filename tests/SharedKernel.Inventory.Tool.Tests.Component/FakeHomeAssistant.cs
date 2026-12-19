using System.Text;
using System.Text.Json.Nodes;
using System.Web;
using Microsoft.AspNetCore.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A stateful loopback Home Assistant with its login flow, token endpoint, WebSocket account commands and MJPEG configuration flow.</summary>
internal sealed class FakeHomeAssistant : IDisposable
{
    /// <summary>The owner's login.</summary>
    internal const string OwnerLogin = "emergency";
    /// <summary>The owner's password.</summary>
    internal const string OwnerPassword = "owner-fixture-secret";
    /// <summary>The administrator's login.</summary>
    internal const string AdministratorLogin = "operations";
    /// <summary>The administrator's password.</summary>
    internal const string AdministratorPassword = "administrator-fixture-secret";
    /// <summary>The ordinary reader's login.</summary>
    internal const string ReaderLogin = "observer";
    /// <summary>The ordinary reader's password.</summary>
    internal const string ReaderPassword = "reader-fixture-secret";
    private const string FlowPath = "/api/config/config_entries/flow/";
    private readonly LoopbackServer server;
    private readonly Lock gate = new();
    private int counter;

    /// <summary>Starts the appliance on an ephemeral loopback port with only its owner.</summary>
    internal FakeHomeAssistant()
    {
        Add(OwnerLogin, OwnerPassword, owner: true).Name = "Declared site owner";
        Add(AdministratorLogin, AdministratorPassword).Name = "Declared administrator";
        Add(ReaderLogin, ReaderPassword, admin: false).Name = "Declared reader";
        server = LoopbackServer.Start(Handle);
    }

    /// <summary>Gets the TCP port of the appliance.</summary>
    internal int Port => server.Port;

    /// <summary>Gets the accounts of the appliance.</summary>
    internal List<FakeHomeAssistantUser> Users { get; } = [];

    /// <summary>Gets the configuration entries as domain and title pairs.</summary>
    internal List<(string Domain, string Title)> Entries { get; } = [];

    /// <summary>Gets every login grant that the appliance issued.</summary>
    internal List<FakeHomeAssistantGrant> Grants { get; } = [];

    /// <summary>Gets each HTTP request as its method and path.</summary>
    internal List<string> Requests { get; } = [];

    /// <summary>Gets the type of each authenticated WebSocket command.</summary>
    internal List<string> Commands { get; } = [];

    /// <summary>Gets the values that were submitted to the camera flow.</summary>
    internal List<JsonObject> Submitted { get; } = [];

    /// <summary>Gets the WebSocket command types that the appliance refuses.</summary>
    internal HashSet<string> Refused { get; } = [];

    /// <summary>Gets the fixed answers by method and path that replace the real route, as status and body.</summary>
    internal Dictionary<string, (int Status, string Json)> Replacements { get; } = [];

    /// <summary>Gets or sets an account listing that replaces the real one.</summary>
    internal JsonNode? Listing { get; set; }

    /// <summary>Gets or sets a value indicating whether account creation answers without an identifier.</summary>
    internal bool MalformedCreate { get; set; }

    /// <summary>Gets or sets a value indicating whether the WebSocket refuses every token.</summary>
    internal bool RejectSocket { get; set; }

    /// <summary>Gets or sets the command after which the appliance drops the connection.</summary>
    internal string? DropAfter { get; set; }

    /// <summary>Gets or sets a value indicating whether writes are acknowledged but have no effect.</summary>
    internal bool IgnoreWrites { get; set; }

    /// <summary>Gets or sets a value indicating whether the camera flow answers with a form and an error.</summary>
    internal bool RefuseCamera { get; set; }

    /// <summary>Gets or sets a value indicating whether grant revocation fails.</summary>
    internal bool RefuseRevocation { get; set; }

    /// <summary>Gets the configuration, HTTP store, restart and backup halves of the appliance.</summary>
    internal FakeHomeAssistantCore Core { get; } = new();

    /// <summary>Gets the endpoint that a declaration names.</summary>
    internal string Endpoint => $"http://127.0.0.1:{Port}";

    /// <summary>Gets the grants that were issued and not revoked.</summary>
    internal IEnumerable<FakeHomeAssistantGrant> Outstanding => Grants.Where(static grant => !grant.Revoked);

    /// <summary>Gets the WebSocket commands that changed state.</summary>
    internal IEnumerable<string> Writes => Commands.Where(static type => type is not ("auth/current_user" or "config/auth/list"));

    /// <summary>Adds an account that already exists on the appliance.</summary>
    internal FakeHomeAssistantUser Add(string login, string password, bool owner = false, bool admin = true, bool system = false)
    {
        var user = new FakeHomeAssistantUser { Id = "user-" + (Users.Count + 1), Name = login, Username = login, Password = password, IsOwner = owner, IsSystem = system };
        if (admin)
        {
            user.Groups.Add("system-admin");
        }

        Users.Add(user);
        return user;
    }

    /// <summary>Returns the account that accepts the login, as the native login flow does.</summary>
    internal FakeHomeAssistantUser? Login(string username, string password)
        => Users.FirstOrDefault(user => user.Username == username && user.Password == password);

    /// <summary>Returns the account that a live bearer token belongs to.</summary>
    internal FakeHomeAssistantUser? Authenticate(string? access)
    {
        if (RejectSocket)
        {
            return null;
        }

        lock (gate)
        {
            return Grants.FirstOrDefault(grant => grant.Access == access && !grant.Revoked)?.User;
        }
    }

    /// <summary>Records and answers one authenticated command, or returns null when it is refused.</summary>
    internal JsonNode? Command(FakeHomeAssistantUser caller, string type, JsonObject request)
    {
        lock (gate)
        {
            Commands.Add(type);
            return Refused.Contains(type) ? null : FakeHomeAssistantAccounts.Apply(this, caller, type, request) ?? Core.Command(type, request);
        }
    }

    /// <summary>Stops the appliance.</summary>
    public void Dispose() => server.Dispose();

    private async Task Handle(HttpContext context)
    {
        if (context.WebSockets.IsWebSocketRequest)
        {
            await FakeHomeAssistantSocket.Serve(context, this, context.RequestAborted).ConfigureAwait(false);
            return;
        }

        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(context.RequestAborted).ConfigureAwait(false);
        var bearer = context.Request.Headers.Authorization.ToString().Replace("Bearer ", string.Empty, StringComparison.Ordinal);
        var path = context.Request.Path.ToUriComponent();
        (int status, string json) answer;
        lock (gate)
        {
            Requests.Add(context.Request.Method + " " + path);
            answer = Route(context.Request.Method, path, context.Request.QueryString.Value ?? string.Empty, body, bearer.Length == 0 ? null : bearer);
        }

        context.Response.StatusCode = answer.status;
        context.Response.ContentType = "application/json";
        await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(answer.json), context.RequestAborted).ConfigureAwait(false);
    }

    private (int Status, string Json) Route(string method, string path, string query, string body, string? bearer)
    {
        if (path.StartsWith("/auth/", StringComparison.Ordinal))
        {
            return Authentication(path, body);
        }

        if (Core.Open(path) is { } open)
        {
            return open;
        }

        if (Authenticate(bearer) is null)
        {
            return (401, "{}");
        }

        if (Replacements.TryGetValue(method + " " + path, out var replacement))
        {
            return replacement;
        }

        if (Core.Route(method, path, query, body) is { } core)
        {
            return core;
        }

        return (method, path) switch
        {
            ("GET", "/api/config/config_entries/entry") => (200, new JsonArray([.. Entries.Select(static e => (JsonNode)new JsonObject { ["domain"] = e.Domain, ["title"] = e.Title, ["entry_id"] = "entry" })]).ToJsonString()),
            ("POST", "/api/config/config_entries/flow") => (200, """{"type":"form","flow_id":"abc123","step_id":"user"}"""),
            ("POST", var flow) when flow.StartsWith(FlowPath, StringComparison.Ordinal) => Finish(body),
            ("DELETE", var flow) when flow.StartsWith(FlowPath, StringComparison.Ordinal) => (200, "{}"),
            _ => (404, "{}")
        };
    }

    private (int Status, string Json) Finish(string body)
    {
        var values = JsonNode.Parse(body)!.AsObject();
        Submitted.Add(values);
        if (RefuseCamera)
        {
            return (200, """{"type":"form","errors":{"base":"cannot_connect"}}""");
        }

        if (!IgnoreWrites)
        {
            Entries.Add(("mjpeg", (string)values["name"]!));
        }

        return (200, """{"type":"create_entry","result":{"entry_id":"entry"}}""");
    }

    private (int Status, string Json) Authentication(string path, string body)
    {
        switch (path)
        {
            case "/auth/login_flow":
                return (200, """{"flow_id":"abc123"}""");
            case "/auth/login_flow/abc123":
                var login = JsonNode.Parse(body)!;
                var user = Login((string)login["username"]!, (string)login["password"]!);
                return user is null
                    ? (200, """{"type":"form","errors":{"base":"invalid_auth"}}""")
                    : (200, new JsonObject { ["type"] = "create_entry", ["result"] = "code-" + user.Id }.ToJsonString());
            default:
                return Token(HttpUtility.ParseQueryString(body));
        }
    }

    private (int Status, string Json) Token(System.Collections.Specialized.NameValueCollection form)
    {
        if (form["action"] == "revoke")
        {
            if (!RefuseRevocation)
            {
                Grants.FirstOrDefault(grant => grant.Refresh == form["token"])?.Revoked = true;
            }

            return (RefuseRevocation ? 500 : 200, "{}");
        }

        var user = Users.First(candidate => "code-" + candidate.Id == form["code"]);
        counter++;
        var grant = new FakeHomeAssistantGrant("access-" + counter, "refresh-" + counter, user);
        Grants.Add(grant);
        return (200, new JsonObject { ["access_token"] = grant.Access, ["refresh_token"] = grant.Refresh }.ToJsonString());
    }
}
