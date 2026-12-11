using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>
/// An in-memory OpenCloud that behaves like the real app-token service: tokens are listed and deleted only by their own account,
/// and an administrator can mint for another account only while impersonation is on.
/// </summary>
internal sealed class FakeOpenCloud : HttpMessageHandler
{
    /// <summary>The administrator's app token.</summary>
    internal const string AdminToken = "fixture admin app token";

    /// <summary>The administrator password that a restored configuration carries.</summary>
    internal const string AdminPassword = "fixture-restored-admin-password";

    private int issued;

    /// <summary>Gets the accounts that exist.</summary>
    internal HashSet<string> Accounts { get; } = new(["admin", "alice", "bob"], StringComparer.Ordinal);

    /// <summary>Gets the tokens that currently authenticate.</summary>
    internal List<FakeAppToken> Tokens { get; } = [];

    /// <summary>Gets or sets whether an administrator may mint for another account.</summary>
    internal bool Impersonation { get; set; }

    /// <summary>Gets the files served from the administrator's space, keyed by path.</summary>
    internal Dictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets the number of drives listed.</summary>
    internal int Drives { get; set; } = 2;

    /// <summary>Gets or sets whether the administrator password authenticates.</summary>
    internal bool AcceptPassword { get; set; } = true;

    /// <summary>Gets or sets the account name the identity endpoint reports, or <see langword="null"/> to report the caller.</summary>
    internal string? ReportedName { get; set; }

    /// <summary>Gets or sets the role identifier that <c>graph/v1.0/me</c> reports once the role assignments are expanded; the default is the ordinary user role.</summary>
    internal string RoleId { get; set; } = "d7beeea8-8ff4-406b-8fb6-ab2dd81e6b11";

    /// <summary>Gets further role identifiers that <c>graph/v1.0/me</c> reports before <see cref="RoleId"/>.</summary>
    internal List<string> OtherRoleIds { get; } = [];

    /// <summary>Gets or sets a value indicating whether the answer leaves out the role assignments even when they are expanded.</summary>
    internal bool OmitRoles { get; set; }

    /// <summary>Gets answers that replace the normal one, keyed by <c>METHOD path</c> or <c>METHOD path as account</c>.</summary>
    internal Dictionary<string, (HttpStatusCode Status, string Body)> Overrides { get; } = [];

    /// <summary>Gets the requests, as <c>METHOD path</c> or <c>METHOD path as account</c>, that fail like a lost connection.</summary>
    internal HashSet<string> Faults { get; } = [];

    /// <summary>Gets the token identifiers whose deletion the service refuses.</summary>
    internal HashSet<string> Undeletable { get; } = [];

    /// <summary>Gets every request in arrival order.</summary>
    internal List<FakeOpenCloudRequest> Requests { get; } = [];

    /// <summary>Gets every credential ever issued, including deleted ones.</summary>
    internal List<string> Credentials { get; } = [];

    /// <summary>Gets or sets an action that runs after each mint, before the answer is sent.</summary>
    internal Action? AfterMint { get; set; }

    /// <summary>Gets the number of tokens an account holds.</summary>
    internal int Held(string user) => Tokens.Count(token => token.User == user);

    /// <summary>Registers a token as if it were minted earlier and returns its credential.</summary>
    internal string Issue(string user)
    {
        issued++;
        var credential = $"fixture credential {issued:D3} for {user}";
        Credentials.Add(credential);
        Tokens.Add(new($"00000000-0000-0000-0000-{issued:D12}", credential, user, $"2026-01-01T00:00:{issued:D2}Z", $"2027-01-01T00:00:{issued:D2}.123456789Z"));
        return credential;
    }

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var account = Authenticate(request.Headers.Authorization, out var named);
        var key = $"{request.Method.Method} {request.RequestUri!.AbsolutePath}";
        Requests.Add(new(request.Method.Method, request.RequestUri.PathAndQuery, named));
        var asAccount = $"{key} as {named}";
        if (Faults.Contains(key) || Faults.Contains(asAccount))
        {
            throw new HttpRequestException("private transport failure");
        }

        if (Overrides.TryGetValue(asAccount, out var replaced) || Overrides.TryGetValue(key, out replaced))
        {
            return Task.FromResult(Reply(replaced.Status, replaced.Body));
        }

        return Task.FromResult(Route(request, key, account));
    }

    private HttpResponseMessage Route(HttpRequestMessage request, string key, string? account)
    {
        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
        var path = request.RequestUri.AbsolutePath;
        if (account is null)
        {
            return Reply(HttpStatusCode.Unauthorized, "");
        }

        return key switch
        {
            "POST /auth-app/tokens" => Mint(account, query["userName"], query["expiry"]),
            "GET /auth-app/tokens" => Reply(HttpStatusCode.OK, new JsonArray([.. Tokens.Where(token => token.User == account).Select(Describe)]).ToJsonString()),
            "DELETE /auth-app/tokens" => Delete(account, query["token"]),
            "PROPFIND /remote.php/webdav/" => Reply((HttpStatusCode)207, "<d:multistatus xmlns:d=\"DAV:\"/>"),
            "GET /graph/v1.0/me" => Reply(HttpStatusCode.OK, Me(account, query["$expand"])),
            "GET /graph/v1.0/drives" => Reply(HttpStatusCode.OK, new JsonObject { ["value"] = new JsonArray([.. Enumerable.Range(0, Drives).Select(index => (JsonNode?)new JsonObject { ["id"] = index })]) }.ToJsonString()),
            _ when request.Method == HttpMethod.Get && path.StartsWith("/remote.php/webdav/", StringComparison.Ordinal)
                => Files.TryGetValue(Uri.UnescapeDataString(path["/remote.php/webdav/".Length..]), out var bytes) ? new(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) } : Reply(HttpStatusCode.NotFound, ""),
            _ => Reply(HttpStatusCode.NotFound, ""),
        };
    }

    private string Me(string account, string? expand)
    {
        var me = new JsonObject { ["onPremisesSamAccountName"] = ReportedName ?? account };
        if (expand == "appRoleAssignments" && !OmitRoles)
        {
            me["appRoleAssignments"] = new JsonArray([.. OtherRoleIds.Append(RoleId).Select(static id => (JsonNode?)new JsonObject { ["appRoleId"] = id })]);
        }

        return me.ToJsonString();
    }

    private HttpResponseMessage Mint(string account, string? user, string? expiry)
    {
        var target = string.IsNullOrEmpty(user) ? account : user;
        if (expiry is null || (target != account && (!Impersonation || !Accounts.Contains(target))))
        {
            return Reply(HttpStatusCode.InternalServerError, "");
        }

        var credential = Issue(target);
        var minted = Tokens[^1];
        AfterMint?.Invoke();
        return Reply(HttpStatusCode.OK, new JsonObject { ["token"] = credential, ["created_date"] = minted.Created, ["expiration_date"] = minted.Expiration, ["label"] = "fixture" }.ToJsonString());
    }

    private HttpResponseMessage Delete(string account, string? id)
    {
        var token = Tokens.Find(candidate => candidate.Id == id && candidate.User == account);
        if (token is null || Undeletable.Contains(token.Id))
        {
            return Reply(HttpStatusCode.InternalServerError, "");
        }

        Tokens.Remove(token);
        return Reply(HttpStatusCode.OK, "");
    }

    private string? Authenticate(AuthenticationHeaderValue? header, out string? named)
    {
        named = null;
        if (header is not { Scheme: "Basic", Parameter: { } parameter })
        {
            return null;
        }

        var pair = Encoding.UTF8.GetString(Convert.FromBase64String(parameter)).Split(':', 2);
        named = pair[0];
        return pair[1] == AdminToken && pair[0] == "admin" || Tokens.Exists(token => token.Credential == pair[1] && token.User == pair[0]) || (AcceptPassword && pair[0] == "admin" && pair[1] == AdminPassword)
            ? pair[0] : null;
    }

    private static JsonNode Describe(FakeAppToken token)
        => new JsonObject { ["token"] = token.Id, ["created_date"] = token.Created, ["expiration_date"] = token.Expiration, ["label"] = "fixture" };

    private static HttpResponseMessage Reply(HttpStatusCode status, string body)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
