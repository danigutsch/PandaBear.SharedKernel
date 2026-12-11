using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Jellyfin server with the one-way startup wizard, sessions, whole-document configuration writes and whole-policy writes.</summary>
internal sealed class FakeJellyfin
{
    private static readonly string[] Fields = ["Client=\"", "Device=\"", "DeviceId=\"", "Version=\""];
    private readonly Dictionary<string, FakeJellyfinUser> sessions = new(StringComparer.Ordinal);
    private readonly List<JsonObject> libraries = [];
    private FakeJellyfinUser? first;
    private int tokens;

    /// <summary>Gets the requests that reached the server.</summary>
    internal List<FakeJellyfinRequest> Requests { get; } = [];

    /// <summary>Gets the accounts.</summary>
    internal List<FakeJellyfinUser> Users { get; } = [];

    /// <summary>Gets a value indicating whether the wizard has been completed.</summary>
    internal bool Completed { get; private set; }

    /// <summary>Gets the network document.</summary>
    internal JsonObject Network { get; } = new()
    {
        ["KnownProxies"] = new JsonArray(),
        ["LocalNetworkSubnets"] = new JsonArray(),
        ["EnableRemoteAccess"] = false,
        ["EnableUPnP"] = true,
        ["AutoDiscovery"] = true,
        ["InternalHttpPort"] = 8096,
        ["EnableIPv4"] = true
    };

    /// <summary>Gets the encoding document.</summary>
    internal JsonObject EncodingDocument { get; } = new() { ["EnableThrottling"] = false, ["EnableSegmentDeletion"] = false, ["HardwareDecodingCodecs"] = new JsonArray("h264"), ["H264Crf"] = 23 };

    /// <summary>Gets the libraries as the API lists them.</summary>
    internal IReadOnlyList<JsonObject> Libraries => libraries;

    /// <summary>Gets the wizard configuration the server received.</summary>
    internal JsonObject? WizardConfiguration { get; set; }

    /// <summary>Gets or sets a status that replaces the answer to every request whose path contains <see cref="FailPath"/>.</summary>
    internal HttpStatusCode? Fail { get; set; }

    /// <summary>Gets or sets the path fragment that <see cref="Fail"/> applies to.</summary>
    internal string FailPath { get; set; } = string.Empty;

    /// <summary>Gets or sets a body that replaces every answer to a GET of a document.</summary>
    internal string? Garbage { get; set; }

    /// <summary>Gets or sets the path that <see cref="Garbage"/> applies to, or an empty string for every document.</summary>
    internal string GarbagePath { get; set; } = string.Empty;

    /// <summary>Gets or sets an exception that every request throws instead of being answered.</summary>
    internal Exception? Crash { get; set; }

    /// <summary>Gets or sets a value indicating whether writes to configuration, policies and libraries are acknowledged but ignored.</summary>
    internal bool IgnoreWrites { get; set; }

    /// <summary>Gets or sets a value indicating whether a successful sign-in omits the token.</summary>
    internal bool OmitToken { get; set; }

    /// <summary>Gets or sets a name that the sign-in reports instead of the signed-in user's own.</summary>
    internal string? ReportedName { get; set; }

    /// <summary>Gets the writes, which are every request that is neither a read nor a sign-in.</summary>
    internal IEnumerable<FakeJellyfinRequest> Writes => Requests.Where(static request => !request.IsRead);

    /// <summary>Creates the administrator through the shortcut a finished wizard leaves behind.</summary>
    internal FakeJellyfinUser Finish(string name, string password)
    {
        var user = new FakeJellyfinUser { Name = name, Password = password };
        user.Policy["IsAdministrator"] = true;
        Users.Add(user);
        first = user;
        Completed = true;
        return user;
    }

    /// <summary>Adds an ordinary account.</summary>
    internal FakeJellyfinUser Add(string name, string password, bool disabled = false, int lockout = 5)
    {
        var user = new FakeJellyfinUser { Name = name, Password = password };
        user.Policy["IsDisabled"] = disabled;
        user.Policy["LoginAttemptsBeforeLockout"] = lockout;
        user.Policy["EnableAllFolders"] = false;
        Users.Add(user);
        return user;
    }

    /// <summary>Starts the wizard as another person would: the user step is done, nothing else.</summary>
    internal void StartWizardAs(string name, string password)
    {
        first = Users.AddAndReturn(new FakeJellyfinUser { Name = name, Password = password });
        first.Policy["IsAdministrator"] = true;
    }

    /// <summary>Adds a library as the API lists it.</summary>
    internal void AddLibrary(string name, string type, params string[] locations)
        => libraries.Add(new JsonObject { ["Name"] = name, ["CollectionType"] = type, ["Locations"] = new JsonArray([.. locations.Select(static item => (JsonNode?)JsonValue.Create(item))]) });

    /// <summary>Returns the one account with this name.</summary>
    internal FakeJellyfinUser User(string name) => Users.Where(user => user.Name == name).ToArray().ShouldHaveSingleItem();

    /// <summary>Removes every library.</summary>
    internal void ClearLibraries() => libraries.Clear();

    /// <summary>Answers one request.</summary>
    internal async Task<HttpResponseMessage> Handle(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct);
        var authorization = request.Headers.TryGetValues("Authorization", out var values) ? values.Single() : null;
        var path = request.RequestUri!.PathAndQuery;
        Requests.Add(new(request.Method.Method, path, authorization, body, request.Headers.Contains("X-Emby-Token")));
        if (Crash is not null)
        {
            throw Crash;
        }

        if (Fail is { } status && path.Contains(FailPath, StringComparison.Ordinal))
        {
            return Reply(status, null);
        }

        return Route(request.Method.Method, path, authorization, body.Length == 0 ? null : JsonNode.Parse(body) as JsonObject);
    }

    private HttpResponseMessage Route(string method, string path, string? authorization, JsonObject? body)
    {
        if (authorization is null || !Fields.All(field => authorization.Contains(field, StringComparison.Ordinal)))
        {
            return Reply(HttpStatusCode.BadRequest, null);
        }

        if (path.StartsWith("/Startup/", StringComparison.Ordinal))
        {
            return Startup(method, path, body);
        }

        if (path == "/Users/AuthenticateByName")
        {
            return SignIn(body);
        }

        var caller = sessions.GetValueOrDefault(Token(authorization));
        return caller is null || caller.Policy["IsAdministrator"]?.GetValue<bool>() != true ? Reply(HttpStatusCode.Unauthorized, null) : Authorized(method, path, caller, body);
    }

    private HttpResponseMessage Startup(string method, string path, JsonObject? body)
    {
        if (Completed)
        {
            return Reply(HttpStatusCode.Unauthorized, null);
        }

        switch (method, path)
        {
            case ("GET", "/Startup/User"):
                return Reply(HttpStatusCode.OK, new JsonObject { ["Name"] = first?.Name ?? "root" });
            case ("GET", "/Startup/Configuration"):
                return Reply(HttpStatusCode.OK, WizardConfiguration ?? new JsonObject { ["ServerName"] = string.Empty, ["UICulture"] = "en-US" });
            case ("POST", "/Startup/Configuration"):
                WizardConfiguration = body;
                return Reply(HttpStatusCode.NoContent, null);
            case ("POST", "/Startup/User") when first is not null:
                return Reply(HttpStatusCode.Forbidden, null);
            case ("POST", "/Startup/User"):
                first = Users.AddAndReturn(new FakeJellyfinUser { Name = body!["Name"]!.GetValue<string>(), Password = body["Password"]!.GetValue<string>() });
                first.Policy["IsAdministrator"] = true;
                return Reply(HttpStatusCode.NoContent, null);
            case ("POST", "/Startup/RemoteAccess"):
                Network["EnableRemoteAccess"] = body!["EnableRemoteAccess"]!.DeepClone();
                return Reply(HttpStatusCode.NoContent, null);
            case ("POST", "/Startup/Complete"):
                Completed = true;
                return Reply(HttpStatusCode.NoContent, null);
            default:
                return Reply(HttpStatusCode.MethodNotAllowed, null);
        }
    }

    private HttpResponseMessage SignIn(JsonObject? body)
    {
        var user = Users.FirstOrDefault(candidate => string.Equals(candidate.Name, body?["Username"]?.GetValue<string>(), StringComparison.OrdinalIgnoreCase));
        if (user is null || user.Password != body!["Pw"]!.GetValue<string>() || user.Policy["IsDisabled"]?.GetValue<bool>() == true)
        {
            return Reply(HttpStatusCode.Unauthorized, null);
        }

        var token = $"fixture-token-{++tokens}";
        sessions[token] = user;
        return Reply(HttpStatusCode.OK, OmitToken ? new JsonObject { ["User"] = new JsonObject { ["Id"] = user.Id } } : new JsonObject { ["AccessToken"] = token, ["User"] = new JsonObject { ["Id"] = user.Id, ["Name"] = ReportedName ?? user.Name, ["Policy"] = user.Policy.DeepClone() } });
    }

    private HttpResponseMessage Authorized(string method, string path, FakeJellyfinUser caller, JsonObject? body)
    {
        if (Garbage is not null && method == "GET" && path.Contains(GarbagePath, StringComparison.Ordinal))
        {
            return new(HttpStatusCode.OK) { Content = new StringContent(Garbage, Encoding.UTF8, "application/json") };
        }

        if (method == "GET")
        {
            return Read(path);
        }

        return path switch
        {
            "/Users/New" => Create(body!),
            _ when path.StartsWith("/Users/", StringComparison.Ordinal) => UserWrite(path, caller, body!),
            _ when path.StartsWith("/System/Configuration/", StringComparison.Ordinal) => Document(path, body!),
            _ when path.StartsWith("/Library/VirtualFolders?", StringComparison.Ordinal) => NewLibrary(path, body!),
            _ => Reply(HttpStatusCode.NotFound, null)
        };
    }

    private HttpResponseMessage Read(string path) => path switch
    {
        "/Users" => Reply(HttpStatusCode.OK, new JsonArray([.. Users.Select(static user => (JsonNode)user.ToJson())])),
        "/System/Configuration/network" => Reply(HttpStatusCode.OK, Network),
        "/System/Configuration/encoding" => Reply(HttpStatusCode.OK, EncodingDocument),
        "/Library/VirtualFolders" => Reply(HttpStatusCode.OK, new JsonArray([.. libraries.Select(static item => item.DeepClone())])),
        _ => Reply(HttpStatusCode.NotFound, null)
    };

    private HttpResponseMessage Create(JsonObject body)
    {
        if (IgnoreWrites)
        {
            return Reply(HttpStatusCode.OK, new JsonObject());
        }

        Users.Add(new FakeJellyfinUser { Name = body["Name"]!.GetValue<string>(), Password = body["Password"]!.GetValue<string>() });
        return Reply(HttpStatusCode.OK, Users[^1].ToJson());
    }

    private HttpResponseMessage UserWrite(string path, FakeJellyfinUser caller, JsonObject body)
    {
        var parts = path.Split('/');
        var user = Users.FirstOrDefault(candidate => candidate.Id == parts[2]);
        if (user is null)
        {
            return Reply(HttpStatusCode.NotFound, null);
        }

        if (parts[3] == "Policy")
        {
            user.Policy = IgnoreWrites ? user.Policy : (JsonObject)body.DeepClone();
            return Reply(HttpStatusCode.NoContent, null);
        }

        // Changing one's own password needs the current one; an administrator resetting somebody else's does not.
        if (user == caller && body["CurrentPw"]?.GetValue<string>() != user.Password)
        {
            return Reply(HttpStatusCode.Forbidden, null);
        }

        user.Password = IgnoreWrites ? user.Password : body["NewPw"]!.GetValue<string>();
        return Reply(HttpStatusCode.NoContent, null);
    }

    private HttpResponseMessage Document(string path, JsonObject body)
    {
        var target = path.EndsWith("network", StringComparison.Ordinal) ? Network : EncodingDocument;
        if (!IgnoreWrites)
        {
            target.Clear();
            foreach (var member in body)
            {
                target[member.Key] = member.Value?.DeepClone();
            }
        }

        return Reply(HttpStatusCode.NoContent, null);
    }

    private HttpResponseMessage NewLibrary(string path, JsonObject body)
    {
        var query = System.Web.HttpUtility.ParseQueryString(path[(path.IndexOf('?', StringComparison.Ordinal) + 1)..]);
        if (!IgnoreWrites)
        {
            AddLibrary(query["name"]!, query["collectionType"]!, body["LibraryOptions"]!["PathInfos"]![0]!["Path"]!.GetValue<string>());
        }

        return Reply(HttpStatusCode.NoContent, null);
    }

    private static string Token(string authorization)
    {
        var start = authorization.IndexOf("Token=\"", StringComparison.Ordinal);
        return start < 0 ? string.Empty : authorization[(start + 7)..].TrimEnd('"');
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, JsonNode? json)
        => new(status) { Content = json is null ? null : new StringContent(json.ToJsonString(), Encoding.UTF8, "application/json") };
}
