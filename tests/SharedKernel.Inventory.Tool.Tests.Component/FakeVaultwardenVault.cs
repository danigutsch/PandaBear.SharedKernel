using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Web;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Vaultwarden that holds only what a real server holds: the password hash and encrypted blobs. It refuses a request the way the real server does when a required field is missing.</summary>
internal sealed class FakeVaultwardenVault
{
    private readonly Dictionary<string, JsonObject> ciphers = new(StringComparer.Ordinal);
    private readonly List<(string Id, string Name, string Key)> organizations = [];
    private readonly List<(string Id, string Name, string OrganizationId)> collections = [];
    private JsonObject? account;
    private string accountHash = string.Empty;

    /// <summary>Gets the JSON body of every request that had one, with the request line, in order.</summary>
    internal List<(string Line, JsonNode Body)> Bodies { get; } = [];

    /// <summary>Gets the scheme and authority of every request, without repeats.</summary>
    internal HashSet<string> Origins { get; } = [];

    /// <summary>Gets the device identifier of every sign-in.</summary>
    internal List<string> DeviceIds { get; } = [];

    /// <summary>Gets or sets the organization role that the profile reports: 0 owner, 1 administrator, 2 user, 3 manager, 4 custom.</summary>
    internal int OrganizationRole { get; set; }

    /// <summary>Gets or sets the value of <c>permissions.editAnyCollection</c> that the profile reports, or <see langword="null"/> to report no permissions object.</summary>
    internal JsonNode? EditAnyCollection { get; set; } = JsonValue.Create(true);

    /// <summary>Gets or sets a value indicating whether every sign-in is refused, whatever its hash.</summary>
    internal bool RefuseAllSignIns { get; set; }

    /// <summary>Gets every request, as <c>METHOD path</c>.</summary>
    internal List<string> Requests { get; } = [];

    /// <summary>Gets every request that changed server state.</summary>
    internal List<string> Writes { get; } = [];

    /// <summary>Gets how many sign-ins the server refused.</summary>
    internal int RefusedSignIns { get; private set; }

    /// <summary>Gets how many accounts the server registered.</summary>
    internal int Registrations { get; private set; }

    /// <summary>Gets or sets whether registration is closed.</summary>
    internal bool RegistrationClosed { get; set; }

    /// <summary>Gets or sets whether the server cannot hand out a verification token because it sends mail.</summary>
    internal bool MailVerification { get; set; }

    /// <summary>Gets or sets the key derivation answer that replaces the stored account's, or <see langword="null"/>.</summary>
    internal JsonObject? PreloginOverride { get; set; }

    /// <summary>Gets the stored account document, or <see langword="null"/> before registration.</summary>
    internal JsonObject? Account => account;

    /// <summary>Gets the organization id, or <see langword="null"/> when none exists.</summary>
    internal string? OrganizationId => organizations.Count == 0 ? null : organizations[0].Id;

    /// <summary>Gets the first collection's id, or <see langword="null"/> when none exists.</summary>
    internal string? CollectionId => collections.Count == 0 ? null : collections[0].Id;

    /// <summary>Gets the first organization's wrapped key.</summary>
    internal string? WrappedOrganizationKey => organizations.Count == 0 ? null : organizations[0].Key;

    /// <summary>Gets the stored items.</summary>
    internal IReadOnlyCollection<JsonObject> Ciphers => ciphers.Values;

    /// <summary>Gets every collection's encrypted name.</summary>
    internal IEnumerable<string> CollectionNames => collections.Select(static collection => collection.Name);

    /// <summary>Removes every item that the predicate selects.</summary>
    /// <param name="selected">Chooses the items to remove.</param>
    internal void Remove(Func<JsonObject, bool> selected)
    {
        foreach (var id in ciphers.Where(pair => selected(pair.Value)).Select(static pair => pair.Key).ToList())
        {
            ciphers.Remove(id);
        }
    }

    /// <summary>Stores an item that someone else put into the collection.</summary>
    /// <param name="document">The item as the server would hold it.</param>
    internal void Put(JsonObject document) => ciphers[document["id"]!.GetValue<string>()] = document;

    /// <summary>Adds a second collection with the given encrypted name.</summary>
    /// <param name="encryptedName">The name, already encrypted.</param>
    internal void AddCollection(string encryptedName) => collections.Add((Guid.NewGuid().ToString(), encryptedName, OrganizationId!));

    /// <summary>Answers one request.</summary>
    internal async Task<HttpResponseMessage> Handle(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.AbsolutePath.TrimStart('/');
        var line = request.Method + " " + path;
        Requests.Add(line);
        Origins.Add(request.RequestUri.GetLeftPart(UriPartial.Authority));
        var text = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (text.Length > 0 && path != "identity/connect/token")
        {
            Bodies.Add((line, JsonNode.Parse(text)!));
        }

        if (request.Method != HttpMethod.Get && path is not "identity/accounts/prelogin" and not "identity/connect/token")
        {
            Writes.Add(line);
        }

        if (!Conforms(path, text))
        {
            throw new InvalidOperationException("The request does not match the server's contract: " + path);
        }

        return Route(request, path, text);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns every response that this test double returns.")]
    private HttpResponseMessage Route(HttpRequestMessage request, string path, string text)
    {
        var authorized = request.Headers.Authorization is { Scheme: "Bearer", Parameter: "fixture-token" };
        return path switch
        {
            "identity/accounts/prelogin" => Json(Prelogin()),
            "identity/accounts/register/send-verification-email" => SendVerification(),
            "identity/accounts/register/finish" => Register(JsonNode.Parse(text)!.AsObject()),
            "identity/connect/token" => SignIn(text),
            _ when !authorized => new HttpResponseMessage(HttpStatusCode.Unauthorized),
            _ => Authenticated(request.Method, path, request.RequestUri!.Query, text.Length == 0 ? null : JsonNode.Parse(text)),
        };
    }

    private HttpResponseMessage Authenticated(HttpMethod method, string path, string query, JsonNode? body)
    {
        var parts = path.Split('/');
        if (path == "api/sync")
        {
            if (query != "?excludeDomains=true")
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
            }

            return Json(new JsonObject
            {
                ["profile"] = new JsonObject
                {
                    ["id"] = account!["id"]!.GetValue<string>(),
                    ["organizations"] = new JsonArray([.. organizations.Select(item => (JsonNode)new JsonObject { ["id"] = item.Id, ["name"] = item.Name, ["key"] = item.Key, ["type"] = OrganizationRole, ["permissions"] = EditAnyCollection is null ? null : new JsonObject { ["editAnyCollection"] = EditAnyCollection.DeepClone() } })])
                }
            });
        }

        if (path == "api/organizations" && method == HttpMethod.Post)
        {
            return CreateOrganization(body!.AsObject());
        }

        if (parts is ["api", "organizations", _, "collections"])
        {
            return method == HttpMethod.Get ? Json(new JsonObject { ["data"] = new JsonArray([.. collections.Select(static item => (JsonNode)new JsonObject { ["id"] = item.Id, ["name"] = item.Name })]) }) : CreateCollection(body!.AsObject());
        }

        if (path == "api/ciphers/organization-details")
        {
            if (HttpUtility.ParseQueryString(query)["organizationId"] != OrganizationId)
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest);
            }

            return Json(new JsonObject { ["data"] = new JsonArray([.. ciphers.Values.Select(static item => item.DeepClone())]) });
        }

        return CipherRequest(method, parts, body);
    }

    private HttpResponseMessage CipherRequest(HttpMethod method, string[] parts, JsonNode? body)
    {
        if (parts is ["api", "ciphers", "create"] && method == HttpMethod.Post)
        {
            var cipher = (JsonObject)body!["cipher"]!.DeepClone();
            if (cipher["encryptedFor"] is null || !Shaped(cipher))
            {
                return new HttpResponseMessage(HttpStatusCode.UnprocessableEntity);
            }

            cipher["id"] = Guid.NewGuid().ToString();
            cipher["collectionIds"] = body["collectionIds"]!.DeepClone();
            cipher["deletedDate"] = null;
            ciphers[cipher["id"]!.GetValue<string>()] = cipher;
            return Json(cipher);
        }

        if (parts is ["api", "ciphers", var id, "admin"] && method == HttpMethod.Put && ciphers.TryGetValue(id, out var existing))
        {
            var replacement = (JsonObject)body!.DeepClone();
            if (replacement["encryptedFor"] is null || !Shaped(replacement))
            {
                return new HttpResponseMessage(HttpStatusCode.UnprocessableEntity);
            }

            replacement["id"] = id;
            replacement["collectionIds"] = existing["collectionIds"]!.DeepClone();
            replacement["deletedDate"] = existing["deletedDate"]?.DeepClone();
            ciphers[id] = replacement;
            return Json(replacement);
        }

        if (parts is ["api", "ciphers", var trashed, "delete-admin"] && method == HttpMethod.Put && ciphers.TryGetValue(trashed, out var doomed))
        {
            doomed["deletedDate"] = "2030-01-01T00:00:00Z";
            return Json(doomed);
        }

        return new HttpResponseMessage(HttpStatusCode.NotFound);
    }

    private static bool Conforms(string path, string text)
        => path switch
        {
            "identity/accounts/prelogin" => Is(text, static body => Filled(body["email"])),
            "identity/accounts/register/send-verification-email" => Is(text, static body => Filled(body["email"]) && Filled(body["name"]) && body["receiveMarketingEmails"] is JsonValue { } flag && flag.GetValue<bool>() == false),
            _ => true
        };

    private static bool Filled(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var text) && text.Length > 0;

    private static bool Is(string text, Func<JsonObject, bool> check) => text.Length > 0 && JsonNode.Parse(text) is JsonObject body && check(body);

    private static bool Shaped(JsonObject cipher)
        => cipher["folderId"] is null && cipher.ContainsKey("folderId") && cipher["favorite"] is JsonValue { } favorite && favorite.GetValue<bool>() == false && cipher["reprompt"]?.GetValue<int>() == 0
           && cipher["fields"] is JsonArray && Filled(cipher["name"]) && cipher["name"]!.GetValue<string>().StartsWith("2.", StringComparison.Ordinal)
           && (cipher["type"]?.GetValue<int>() == 1 ? cipher["login"] is JsonObject login && login["uris"] is JsonArray && Filled(login["password"]) && login.ContainsKey("totp") : cipher["secureNote"]?["type"]?.GetValue<int>() == 0);

    private HttpResponseMessage CreateOrganization(JsonObject body)
    {
        if (body["planType"]?.GetValue<int>() != 0 || body["billingEmail"]?.GetValue<string>() != account?["email"]?.GetValue<string>() || !Filled(body["keys"]?["publicKey"]) || !Filled(body["keys"]?["encryptedPrivateKey"])
            || body["collectionName"]?.GetValue<string>() is not { } encrypted || !encrypted.StartsWith("2.", StringComparison.Ordinal))
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }

        var id = Guid.NewGuid().ToString();
        organizations.Add((id, body["name"]!.GetValue<string>(), body["key"]!.GetValue<string>()));
        collections.Add((Guid.NewGuid().ToString(), body["collectionName"]!.GetValue<string>(), id));
        return Json(new JsonObject { ["id"] = id });
    }

    private HttpResponseMessage CreateCollection(JsonObject body)
    {
        if (!body.ContainsKey("externalId") || body["externalId"] is not null || body["groups"] is not JsonArray { Count: 0 } || body["users"] is not JsonArray { Count: 0 })
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }

        var id = Guid.NewGuid().ToString();
        collections.Add((id, body["name"]!.GetValue<string>(), OrganizationId!));
        return Json(new JsonObject { ["id"] = id });
    }

    private JsonObject Prelogin()
        => PreloginOverride ?? (account is null
            ? new JsonObject { ["kdf"] = 0, ["kdfIterations"] = 600_000 }
            : new JsonObject { ["kdf"] = account["kdf"]!.DeepClone(), ["kdfIterations"] = account["kdfIterations"]!.DeepClone(), ["kdfMemory"] = account["kdfMemory"]?.DeepClone(), ["kdfParallelism"] = account["kdfParallelism"]?.DeepClone() });

    private HttpResponseMessage SendVerification()
        => RegistrationClosed ? new HttpResponseMessage(HttpStatusCode.NotFound) : MailVerification ? new HttpResponseMessage(HttpStatusCode.NoContent) : Text("fixture-verification-token");

    private HttpResponseMessage Register(JsonObject body)
    {
        if (account is not null || RegistrationClosed || body["emailVerificationToken"]?.GetValue<string>() != "fixture-verification-token" || body["userSymmetricKey"] is null || body["userAsymmetricKeys"] is null)
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }

        account = (JsonObject)body.DeepClone();
        account["id"] = Guid.NewGuid().ToString();
        accountHash = body["masterPasswordHash"]!.GetValue<string>();
        Registrations++;
        return new HttpResponseMessage(HttpStatusCode.OK);
    }

    private HttpResponseMessage SignIn(string form)
    {
        var fields = HttpUtility.ParseQueryString(form);
        if (fields["grant_type"] != "password" || fields["scope"] != "api offline_access" || fields["client_id"] != "web" || fields["deviceType"] != "9" || fields["deviceName"] != "sharedkernel-inventory"
            || string.IsNullOrEmpty(fields["deviceIdentifier"]) || string.IsNullOrEmpty(fields["username"]) || fields["username"] != fields["username"]!.Trim())
        {
            return new HttpResponseMessage(HttpStatusCode.BadRequest);
        }

        DeviceIds.Add(fields["deviceIdentifier"] ?? string.Empty);
        if (RefuseAllSignIns || account is null || fields["password"] != accountHash || !string.Equals(fields["username"], account["email"]!.GetValue<string>(), StringComparison.OrdinalIgnoreCase))
        {
            RefusedSignIns++;
            return new HttpResponseMessage(HttpStatusCode.BadRequest) { Content = new StringContent("""{"error":"invalid_grant"}""", Encoding.UTF8, "application/json") };
        }

        return Json(new JsonObject
        {
            ["access_token"] = "fixture-token",
            ["Key"] = account["userSymmetricKey"]!.GetValue<string>(),
            ["PrivateKey"] = account["userAsymmetricKeys"]!["encryptedPrivateKey"]!.GetValue<string>()
        });
    }

    private static HttpResponseMessage Json(JsonNode node) => new(HttpStatusCode.OK) { Content = new StringContent(node.ToJsonString(), Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Text(string text) => new(HttpStatusCode.OK) { Content = new StringContent(text, Encoding.UTF8, "text/plain") };
}
