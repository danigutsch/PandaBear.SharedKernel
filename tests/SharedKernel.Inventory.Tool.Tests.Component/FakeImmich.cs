using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Immich API whose state changes as the tool writes, with injectable failures and ignored writes.</summary>
internal sealed class FakeImmich
{
    /// <summary>The password of the break-glass administrator, once it exists.</summary>
    internal const string Password = "fixture-password";
    /// <summary>The OAuth client secret the declaration names.</summary>
    internal const string ClientSecret = "fixture-client-secret";
    /// <summary>The photo owner's API key.</summary>
    internal const string ApiKey = "fixture-api-key";
    private readonly List<JsonObject> users = [];
    private readonly Dictionary<string, string> tokens = new(StringComparer.Ordinal);
    private readonly List<(string Method, string Fragment, HttpStatusCode Status)> failures = [];
    private readonly List<(string Method, string Fragment, Exception Failure)> drops = [];
    private readonly Dictionary<string, string> replacements = new(StringComparer.Ordinal);
    private int tokenCount;

    /// <summary>Initializes a fresh instance with no administrator and Immich's usual settings.</summary>
    internal FakeImmich()
    {
        Config = JsonNode.Parse("""
            {
              "oauth": { "enabled": false, "issuerUrl": "", "clientId": "", "clientSecret": "", "scope": "openid email profile", "buttonText": "Login with OAuth",
                "autoRegister": true, "autoLaunch": false, "mobileOverrideEnabled": false, "mobileRedirectUri": "", "timeout": 30000 },
              "storageTemplate": { "enabled": false, "hashVerificationEnabled": true, "template": "{{y}}/{{y}}-{{MM}}-{{dd}}/{{filename}}" },
              "passwordLogin": { "enabled": true },
              "backup": { "database": { "enabled": true, "cronExpression": "0 02 * * *", "keepLastAmount": 14 } },
              "machineLearning": { "enabled": false, "urls": ["http://immich-machine-learning:3003"] },
              "ffmpeg": { "accel": "disabled", "accelDecode": false, "crf": 23 },
              "job": { "thumbnailGeneration": { "concurrency": 3 }, "videoConversion": { "concurrency": 1 }, "smartSearch": { "concurrency": 2 } }
            }
            """)!.AsObject();
    }

    /// <summary>Gets or sets whether the first administrator exists.</summary>
    internal bool Initialized { get; set; }

    /// <summary>Gets or sets the address the administrator signs in with.</summary>
    internal string AdminEmail { get; set; } = string.Empty;

    /// <summary>Gets or sets the administrator's password.</summary>
    internal string AdminPassword { get; set; } = string.Empty;

    /// <summary>Gets or sets the administrator's display name.</summary>
    internal string AdminName { get; set; } = string.Empty;

    /// <summary>Gets or sets the settings document, which a write replaces whole as Immich does.</summary>
    internal JsonObject Config { get; set; }

    /// <summary>Gets or sets whether the settings document ignores a write while acknowledging it.</summary>
    internal bool IgnoreConfigWrites { get; set; }

    /// <summary>Gets or sets whether an upload is acknowledged as created without storing anything.</summary>
    internal bool IgnoreUploads { get; set; }

    /// <summary>Makes the next request whose method and path match fail as a dropped connection does, with no status.</summary>
    internal void Drop(string method, string fragment, Exception? failure = null) => drops.Add((method, fragment, failure ?? new HttpRequestException("The connection was dropped.")));

    /// <summary>Makes every GET whose path equals <paramref name="path"/> answer with <paramref name="json"/>, such as a malformed document.</summary>
    internal void Replace(string path, string json) => replacements[path] = json;

    /// <summary>Gets or sets a body that replaces the answer of the checksum check, such as one that omits a file.</summary>
    internal string? BulkCheckAnswer { get; set; }

    /// <summary>Gets or sets a function that replaces the verdict for one checksum-check item, given its identifier.</summary>
    internal Func<string, JsonObject>? VerdictFor { get; set; }

    /// <summary>Gets or sets a body that replaces the answer of an upload, such as one with an unknown status.</summary>
    internal string? UploadAnswer { get; set; }

    /// <summary>Gets or sets what runs after each stored upload, with the number of uploads so far.</summary>
    internal Action<int>? AfterUpload { get; set; }

    /// <summary>Gets the assets of the photo owner, by checksum, with whether each is in the trash.</summary>
    internal Dictionary<string, bool> Assets { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the decoded uploads, in order.</summary>
    internal List<FakeImmichUpload> Uploads { get; } = [];

    /// <summary>Gets the checksum headers that uploads carried, in order.</summary>
    internal List<string> UploadChecksums { get; } = [];

    /// <summary>Gets the requests that reached the instance with their authentication.</summary>
    internal List<(string Method, string Path, string? Body, string? Bearer, string? Key)> Requests { get; } = [];

    /// <summary>Gets the access tokens that were issued, which no transcript may show.</summary>
    internal List<string> IssuedTokens { get; } = [];

    /// <summary>Gets how many sessions were ended.</summary>
    internal int Logouts { get; private set; }

    /// <summary>Gets how many sessions were opened.</summary>
    internal int Logins { get; private set; }

    /// <summary>Gets the requests that could change state, without the checksum question that only reads.</summary>
    internal IEnumerable<(string Method, string Path, string? Body, string? Bearer, string? Key)> Writes
        => Requests.Where(static r => r.Method != "GET" && !r.Path.EndsWith("bulk-upload-check", StringComparison.Ordinal) && !r.Path.EndsWith("auth/login", StringComparison.Ordinal) && !r.Path.EndsWith("auth/logout", StringComparison.Ordinal));

    /// <summary>Gets or sets the email of the account that owns the API key.</summary>
    internal string KeyOwnerEmail { get; set; } = "photos@example.test";

    /// <summary>Gets or sets a value indicating whether the owner of the API key is an administrator.</summary>
    internal bool KeyOwnerIsAdmin { get; set; }

    /// <summary>Gets or sets a value indicating whether the API key may read its own account.</summary>
    internal bool KeyMayReadAccount { get; set; } = true;

    /// <summary>Adds an account other than the administrator.</summary>
    internal void AddUser(string id, string email, bool isAdmin) => users.Add(new JsonObject { ["id"] = id, ["email"] = email, ["name"] = id, ["isAdmin"] = isAdmin });

    /// <summary>Returns whether an account holds the administrator role.</summary>
    internal bool IsAdmin(string id) => users.First(user => user["id"]!.GetValue<string>() == id)["isAdmin"]!.GetValue<bool>();

    /// <summary>Makes the next request whose method and path match fail with the status.</summary>
    internal void Fail(string method, string fragment, HttpStatusCode status) => failures.Add((method, fragment, status));

    /// <summary>Creates the administrator as an earlier run would have.</summary>
    internal void SeedAdministrator(string email, string password, string name)
        => (Initialized, AdminEmail, AdminPassword, AdminName) = (true, email, password, name);

    /// <summary>Answers one request.</summary>
    internal HttpResponseMessage Handle(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath["/api/".Length..];
        var bytes = request.Content?.ReadAsByteArrayAsync(TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        var isJson = request.Content?.Headers.ContentType?.MediaType == "application/json";
        var bearer = request.Headers.Authorization?.Parameter;
        var key = request.Headers.TryGetValues("x-api-key", out var values) ? values.Single() : null;
        Requests.Add((request.Method.Method, path, isJson ? Encoding.UTF8.GetString(bytes!) : null, bearer, key));
        if (drops.FindIndex(d => d.Method == request.Method.Method && path.Contains(d.Fragment, StringComparison.Ordinal)) is >= 0 and var dropped)
        {
            var failure = drops[dropped].Failure;
            drops.RemoveAt(dropped);
            throw failure;
        }

        if (failures.FindIndex(f => f.Method == request.Method.Method && path.Contains(f.Fragment, StringComparison.Ordinal)) is >= 0 and var failed)
        {
            var status = failures[failed].Status;
            failures.RemoveAt(failed);
            return Reply(status, "{}");
        }

        if (request.Method == HttpMethod.Get && replacements.TryGetValue(path, out var replaced))
        {
            return Reply(HttpStatusCode.OK, replaced);
        }

        var body = isJson && bytes!.Length > 0 ? JsonNode.Parse(bytes) : null;
        var authorized = path == "server/media-types" || (bearer is not null && tokens.ContainsKey(bearer)) || (key == ApiKey && path.EndsWith("bulk-upload-check", StringComparison.Ordinal)) || (key == ApiKey && path is "assets" or "assets/statistics") || (key == ApiKey && bearer is null && path == "users/me" && KeyMayReadAccount);
        if (path is "server/config" or "auth/login" or "auth/admin-sign-up")
        {
            return Open(path, body as JsonObject);
        }

        if (!authorized)
        {
            return Reply(HttpStatusCode.Unauthorized, """{"message":"Authentication required"}""");
        }

        return Authenticated(request, path, body, bytes, bearer);
    }

    private HttpResponseMessage Open(string path, JsonObject? body)
    {
        if (path == "server/config")
        {
            return Reply(HttpStatusCode.OK, new JsonObject { ["isInitialized"] = Initialized }.ToJsonString());
        }

        if (path == "auth/admin-sign-up")
        {
            if (Initialized)
            {
                return Reply(HttpStatusCode.BadRequest, """{"message":"Admin setup is not available"}""");
            }

            SeedAdministrator(body!["email"]!.GetValue<string>(), body["password"]!.GetValue<string>(), body["name"]!.GetValue<string>());
            return Reply(HttpStatusCode.Created, new JsonObject { ["email"] = AdminEmail, ["name"] = AdminName, ["isAdmin"] = true }.ToJsonString());
        }

        if (!Initialized || !string.Equals(body!["email"]!.GetValue<string>(), AdminEmail, StringComparison.OrdinalIgnoreCase) || body["password"]!.GetValue<string>() != AdminPassword)
        {
            return Reply(HttpStatusCode.Unauthorized, """{"message":"Incorrect email or password"}""");
        }

        var token = "issued-access-token-" + ++tokenCount;
        tokens[token] = AdminEmail;
        IssuedTokens.Add(token);
        Logins++;
        return Reply(HttpStatusCode.Created, new JsonObject { ["accessToken"] = token, ["userEmail"] = AdminEmail, ["isAdmin"] = true }.ToJsonString());
    }

    private HttpResponseMessage Authenticated(HttpRequestMessage request, string path, JsonNode? body, byte[]? bytes, string? bearer)
    {
        var method = request.Method.Method;
        switch (method, path)
        {
            case ("POST", "auth/logout"):
                Logouts++;
                tokens.Remove(bearer!);
                return Reply(HttpStatusCode.OK, """{"successful":true}""");
            case ("GET", "users/me"):
                if (bearer is null)
                {
                    return Reply(HttpStatusCode.OK, new JsonObject { ["email"] = KeyOwnerEmail, ["name"] = "Photos", ["isAdmin"] = KeyOwnerIsAdmin }.ToJsonString());
                }

                return Reply(HttpStatusCode.OK, new JsonObject { ["email"] = AdminEmail, ["name"] = AdminName, ["isAdmin"] = true }.ToJsonString());
            case ("PUT", "users/me"):
                AdminName = body!["name"]!.GetValue<string>();
                return Reply(HttpStatusCode.OK, "{}");
            case ("GET", "admin/users"):
                return Reply(HttpStatusCode.OK, new JsonArray([.. users.Select(static user => user.DeepClone()), new JsonObject { ["id"] = "admin", ["email"] = AdminEmail, ["isAdmin"] = true }]).ToJsonString());
            case ("GET", "system-config"):
                return Reply(HttpStatusCode.OK, Config.ToJsonString());
            case ("PUT", "system-config"):
                Config = IgnoreConfigWrites ? Config : body!.AsObject();
                return Reply(HttpStatusCode.OK, Config.ToJsonString());
            case ("PUT", _) when path.StartsWith("admin/users/", StringComparison.Ordinal):
                users.First(user => user["id"]!.GetValue<string>() == path["admin/users/".Length..])["isAdmin"] = body!["isAdmin"]!.GetValue<bool>();
                return Reply(HttpStatusCode.OK, "{}");
            default:
                return Photos(request, method, path, body, bytes);
        }
    }

    private HttpResponseMessage Photos(HttpRequestMessage request, string method, string path, JsonNode? body, byte[]? bytes)
    {
        return (method, path) switch
        {
            ("GET", "server/media-types") => Reply(HttpStatusCode.OK, """{"image":[".jpg",".jpeg",".png",".heic"],"video":[".mp4",".mov"],"sidecar":[".xmp"]}"""),
            ("GET", "assets/statistics") => Reply(HttpStatusCode.OK, new JsonObject { ["total"] = Assets.Count(static asset => !asset.Value) }.ToJsonString()),
            ("POST", "assets/bulk-upload-check") => Reply(HttpStatusCode.OK, BulkCheckAnswer ?? new JsonObject { ["results"] = new JsonArray([.. body!["assets"]!.AsArray().Select(Verdict)]) }.ToJsonString()),
            ("POST", "assets") => Upload(request, bytes!),
            _ => Reply(HttpStatusCode.NotFound, "{}")
        };
    }

    private HttpResponseMessage Upload(HttpRequestMessage request, byte[] bytes)
    {
        var boundary = request.Content!.Headers.ContentType!.Parameters.First(static p => p.Name == "boundary").Value!.Trim('"');
        var upload = FakeImmichUpload.Parse(bytes, boundary);
        Uploads.Add(upload);
        UploadChecksums.Add(request.Headers.TryGetValues("x-immich-checksum", out var header) ? header.Single() : string.Empty);
        var checksum = ImmichSha1.Of(upload.File);
        if (Assets.ContainsKey(checksum))
        {
            return Reply(HttpStatusCode.OK, """{"id":"existing","status":"duplicate"}""");
        }

        if (!IgnoreUploads)
        {
            Assets[checksum] = false;
        }

        AfterUpload?.Invoke(Uploads.Count);
        return Reply(HttpStatusCode.Created, UploadAnswer ?? """{"id":"new","status":"created"}""");
    }

    private JsonNode Verdict(JsonNode? asset)
    {
        var checksum = asset!["checksum"]!.GetValue<string>();
        if (VerdictFor is not null)
        {
            return VerdictFor(asset["id"]!.GetValue<string>());
        }

        return Assets.TryGetValue(checksum, out var trashed)
            ? new JsonObject { ["id"] = asset["id"]!.GetValue<string>(), ["action"] = "reject", ["reason"] = "duplicate", ["assetId"] = "x", ["isTrashed"] = trashed }
            : new JsonObject { ["id"] = asset["id"]!.GetValue<string>(), ["action"] = "accept" };
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
