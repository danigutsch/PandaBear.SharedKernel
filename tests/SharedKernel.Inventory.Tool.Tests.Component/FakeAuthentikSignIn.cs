using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Authentik with health, discovery, authorization, a token endpoint and a stateful flow executor that tracks sessions and tokens.</summary>
internal sealed class FakeAuthentikSignIn
{
    private const string Origin = "https://auth.test";
    private readonly Dictionary<string, string> secrets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> redirects = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> flowStages = new(StringComparer.Ordinal);
    private readonly HashSet<string> sessions = new(StringComparer.Ordinal);
    private int counter;

    /// <summary>Gets the requests that reached the server, with the method and the path and query.</summary>
    internal List<(string Method, string Path)> Requests { get; } = [];

    /// <summary>Gets every request with the headers the break-glass check controls.</summary>
    internal List<AuthentikExchange> Exchanges { get; } = [];

    /// <summary>Gets or sets a value indicating whether the default authentication flow cannot be resolved.</summary>
    internal bool NoAuthenticationFlow { get; set; }

    /// <summary>Gets or sets a value indicating whether ending a session also sends an expiring session cookie.</summary>
    internal bool ExpireSessionCookieOnLogout { get; set; }

    /// <summary>Gets or sets a value indicating whether the server does not answer.</summary>
    internal bool Down { get; set; }

    /// <summary>Gets or sets the status that both health endpoints answer.</summary>
    internal HttpStatusCode Health { get; set; } = HttpStatusCode.NoContent;

    /// <summary>Gets or sets a value indicating whether an error is returned as a redirect carrying the error in the fragment, as the implicit response mode does.</summary>
    internal bool ErrorInFragment { get; set; }

    /// <summary>Gets or sets a value indicating whether an error is returned as a redirect carrying the error in the query.</summary>
    internal bool ErrorInQuery { get; set; }

    /// <summary>Gets or sets an issuer that replaces the real one in every discovery document.</summary>
    internal string? Issuer { get; set; }

    /// <summary>Gets or sets a value indicating whether the identification stage also asks for the password.</summary>
    internal bool CombinedLogin { get; set; }

    /// <summary>Gets or sets a value indicating whether a second factor follows the password stage.</summary>
    internal bool SecondFactor { get; set; }

    /// <summary>Gets or sets a value indicating whether the discovery document is an HTML page with status 200.</summary>
    internal bool DiscoveryIsHtml { get; set; }

    /// <summary>Gets or sets a value indicating whether ending a session has no effect.</summary>
    internal bool LogoutBroken { get; set; }

    /// <summary>Gets the scripted answers of the flow executor; while any are left they replace the real flow, one per request.</summary>
    internal Queue<ScriptedAnswer> Script { get; } = new();

    /// <summary>Gets or sets an answer that replaces the token endpoint's.</summary>
    internal ScriptedAnswer? TokenReply { get; set; }

    /// <summary>Gets or sets a user name that the current-user endpoint reports instead of the real one.</summary>
    internal string? MeUser { get; set; }

    /// <summary>Gets or sets a JSON web key set address that replaces the real one in every discovery document.</summary>
    internal string? Jwks { get; set; }

    /// <summary>Gets the number of authenticated sessions that exist.</summary>
    internal int Sessions => sessions.Count;

    /// <summary>Gets the number of tokens the server issued.</summary>
    internal int TokensIssued { get; private set; }

    /// <summary>Gets or sets the password of the account.</summary>
    internal string Password { get; set; } = "break-glass-secret-value";

    /// <summary>Registers an application: client id, secret and the one redirect URI it allows.</summary>
    internal void AddClient(string clientId, string secret, string redirectUri)
    {
        secrets[clientId] = secret;
        redirects[clientId] = [redirectUri];
    }

    /// <summary>Changes the secret that the provider holds for a client.</summary>
    internal void RotateSecret(string clientId, string secret) => secrets[clientId] = secret;

    /// <summary>Answers one request.</summary>
    internal HttpResponseMessage Handle(HttpRequestMessage request)
    {
        var uri = request.RequestUri!;
        Requests.Add((request.Method.Method, uri.PathAndQuery));
        Exchanges.Add(new(request.Method.Method, uri.PathAndQuery, Header(request, "Cookie"), Header(request, "Accept"), Header(request, "X-authentik-CSRF")));
        if (Down)
        {
            throw new HttpRequestException("connection refused");
        }

        var path = uri.AbsolutePath;
        if (NoAuthenticationFlow && path == "/flows/-/default/authentication/")
        {
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        return path switch
        {
            "/-/health/live/" or "/-/health/ready/" => new(Health),
            "/flows/-/default/authentication/" => Redirect("/if/flow/default-authentication-flow/"),
            "/flows/-/default/invalidation/" => Redirect("/if/flow/default-invalidation-flow/"),
            "/application/o/authorize/" => Authorize(uri),
            "/application/o/token/" => Token(request),
            "/api/v3/core/users/me/" => Me(request),
            _ when path.StartsWith("/if/flow/", StringComparison.Ordinal) => Text("<html>authentik</html>", "text/html"),
            _ when path.StartsWith("/api/v3/flows/executor/", StringComparison.Ordinal) => Executor(request, path.Split('/', StringSplitOptions.RemoveEmptyEntries)[4]),
            _ when path.EndsWith("/.well-known/openid-configuration", StringComparison.Ordinal) => Discovery(path.Split('/', StringSplitOptions.RemoveEmptyEntries)[2]),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        };
    }

    private HttpResponseMessage Discovery(string slug)
    {
        if (DiscoveryIsHtml)
        {
            return Text("<html>502 Bad Gateway</html>", "text/html");
        }

        var issuer = $"{Origin}/application/o/{slug}/";
        return Json(new JsonObject
        {
            ["issuer"] = Issuer ?? issuer,
            ["authorization_endpoint"] = $"{Origin}/application/o/authorize/",
            ["token_endpoint"] = $"{Origin}/application/o/token/",
            ["jwks_uri"] = Jwks ?? issuer + "jwks/"
        });
    }

    private HttpResponseMessage Authorize(Uri uri)
    {
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var client = query["client_id"] ?? string.Empty;
        var redirect = query["redirect_uri"] ?? string.Empty;
        if (!secrets.ContainsKey(client) || !redirects[client].Contains(redirect))
        {
            return ErrorInFragment ? Redirect($"{redirect}#error=invalid_request&error_description=bad+client&state={query["state"]}")
                : ErrorInQuery ? Redirect($"{redirect}?error=invalid_request&error_description=bad+client&state={query["state"]}")
                : Text("<html>Redirect URI Error</html>", "text/html", HttpStatusCode.BadRequest);
        }

        return Redirect("/if/flow/default-authentication-flow/?next=%2F");
    }

    private HttpResponseMessage Token(HttpRequestMessage request)
    {
        if (TokenReply is { } scripted)
        {
            return scripted.Respond();
        }

        var form = System.Web.HttpUtility.ParseQueryString(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult());
        var known = secrets.TryGetValue(form["client_id"] ?? string.Empty, out var secret) && secret == form["client_secret"];
        return known ? Json(new JsonObject { ["error"] = "invalid_grant" }, HttpStatusCode.BadRequest) : Json(new JsonObject { ["error"] = "invalid_client" }, HttpStatusCode.Unauthorized);
    }

    private HttpResponseMessage Me(HttpRequestMessage request)
        => Session(request) is { } id && sessions.Contains(id) ? Json(new JsonObject { ["user"] = new JsonObject { ["username"] = MeUser ?? "akadmin" } }) : new(HttpStatusCode.Forbidden);

    private HttpResponseMessage Executor(HttpRequestMessage request, string slug)
    {
        if (slug != "default-invalidation-flow" && Script.TryDequeue(out var scripted))
        {
            return scripted.Respond();
        }

        var flow = Cookie(request, "authentik_flow");
        List<string> cookies = [];
        if (flow is null || !flowStages.ContainsKey(flow))
        {
            flow = "flow-" + (++counter).ToString(System.Globalization.CultureInfo.InvariantCulture);
            flowStages[flow] = "ak-stage-identification";
            cookies.AddRange([$"authentik_flow={flow}; Path=/", "authentik_csrf=csrf-" + flow + "; Path=/"]);
        }

        if (slug == "default-invalidation-flow")
        {
            return Invalidate(request, cookies);
        }

        if (request.Method == HttpMethod.Post && Cookie(request, "authentik_csrf") != request.Headers.GetValues("X-authentik-CSRF").Single())
        {
            return new(HttpStatusCode.Forbidden);
        }

        if (request.Method == HttpMethod.Post)
        {
            Advance(request, flow, cookies);
        }

        return Complete(cookies, Challenge(flowStages[flow]));
    }

    private HttpResponseMessage Invalidate(HttpRequestMessage request, List<string> cookies)
    {
        if (!LogoutBroken && Session(request) is { } id)
        {
            sessions.Remove(id);
        }

        if (ExpireSessionCookieOnLogout)
        {
            cookies.Add("authentik_session=; Path=/");
        }

        return Complete(cookies, new JsonObject { ["component"] = "xak-flow-redirect", ["to"] = "/" });
    }

    private void Advance(HttpRequestMessage request, string flow, List<string> cookies)
    {
        var body = JsonNode.Parse(request.Content!.ReadAsStringAsync().GetAwaiter().GetResult())!.AsObject();
        var stage = flowStages[flow];
        var password = body["password"]?.GetValue<string>();
        if (stage == "ak-stage-identification" && body["uid_field"]?.GetValue<string>() == "akadmin")
        {
            flowStages[flow] = CombinedLogin ? Login(password, cookies) : "ak-stage-password";
        }
        else if (stage == "ak-stage-password")
        {
            flowStages[flow] = Login(password, cookies);
        }
    }

    private string Login(string? password, List<string> cookies)
    {
        if (password != Password)
        {
            return "denied-password";
        }

        if (SecondFactor)
        {
            return "ak-stage-authenticator-validate";
        }

        var id = "session-" + (++counter).ToString(System.Globalization.CultureInfo.InvariantCulture);
        sessions.Add(id);
        cookies.Add($"authentik_session={id}; Path=/");
        return "xak-flow-redirect";
    }

    private JsonObject Challenge(string stage) => stage switch
    {
        "denied-password" => new() { ["component"] = "ak-stage-password", ["response_errors"] = new JsonObject { ["password"] = new JsonArray(new JsonObject { ["string"] = "Invalid password" }) } },
        "ak-stage-identification" => new() { ["component"] = stage, ["password_fields"] = CombinedLogin },
        _ => new() { ["component"] = stage }
    };

    private static HttpResponseMessage Complete(List<string> cookies, JsonObject challenge)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(challenge.ToJsonString(), Encoding.UTF8, "application/json") };
        foreach (var cookie in cookies)
        {
            response.Headers.Add("Set-Cookie", cookie);
        }

        return response;
    }

    private static string? Header(HttpRequestMessage request, string name) => request.Headers.TryGetValues(name, out var values) ? string.Join("; ", values) : null;

    private static string? Session(HttpRequestMessage request) => Cookie(request, "authentik_session");

    private static string? Cookie(HttpRequestMessage request, string name)
        => request.Headers.TryGetValues("Cookie", out var values)
            ? values.SelectMany(static value => value.Split("; ")).Select(static pair => pair.Split('=', 2)).Where(pair => pair[0] == name).Select(static pair => pair[1]).FirstOrDefault() : null;

    private static HttpResponseMessage Redirect(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.TryAddWithoutValidation("Location", location);
        return response;
    }

    private static HttpResponseMessage Json(JsonObject body, HttpStatusCode status = HttpStatusCode.OK)
        => Text(body.ToJsonString(), "application/json", status);

    private static HttpResponseMessage Text(string body, string type, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, type) };
}
