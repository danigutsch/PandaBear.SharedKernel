using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Authentik with the flow executor, the provider authorization flow, discovery, the token endpoint, user info, forward authentication and the invalidation flow that a recovery check reads.</summary>
internal sealed class FakeRecoveryAuthentik(DateTimeOffset now)
{
    /// <summary>The synthetic origin.</summary>
    internal const string Origin = "https://auth.test";

    /// <summary>The identity's password.</summary>
    internal const string Password = "pw-value";

    /// <summary>The base32 secret of the identity's authenticator.</summary>
    internal const string TotpSecret = "JBSWY3DPEHPK3PXP";

    /// <summary>The application's client secret.</summary>
    internal const string ClientSecret = "cs-value";

    private readonly List<string> stages = ["ak-stage-identification", "ak-stage-password", "ak-stage-authenticator-validate"];
    private int stage;
    private string authorizationState = string.Empty;
    private string authorizationNonce = string.Empty;

    /// <summary>Gets the requests that reached the server.</summary>
    internal List<(string Method, string Path)> Requests { get; } = [];

    /// <summary>Gets every request in full.</summary>
    internal List<CapturedRequest> Captured { get; } = [];

    /// <summary>Gets or sets a value indicating whether the server does not answer.</summary>
    internal bool Down { get; set; }

    /// <summary>Gets or sets the component of the stage after the password, or <see langword="null"/> to skip the second factor.</summary>
    internal string? SecondStage { get; set; } = "ak-stage-authenticator-validate";

    /// <summary>Gets or sets a value indicating whether the instance issues no consent-free code.</summary>
    internal bool ConsentRequired { get; set; }

    /// <summary>Gets or sets the issuer in the discovery document.</summary>
    internal string Issuer { get; set; } = Origin + "/application/o/app-one/";

    /// <summary>Gets or sets a value indicating whether the ID token carries another nonce.</summary>
    internal bool WrongNonce { get; set; }

    /// <summary>Gets or sets the username that user info and the session report.</summary>
    internal string Reported { get; set; } = "tester";

    /// <summary>Gets or sets a value indicating whether the token endpoint refuses the code.</summary>
    internal bool TokenRefused { get; set; }

    /// <summary>Gets or sets a value indicating whether the invalidation flow leaves the session valid.</summary>
    internal bool SessionSurvives { get; set; }

    /// <summary>Gets or sets a value indicating whether forward authentication admits the identity.</summary>
    internal bool ForwardAdmits { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the sign-in flow does not redirect from its default path.</summary>
    internal bool NoFlow { get; set; }

    /// <summary>Gets or sets a status that the authorization endpoint answers instead of its redirect.</summary>
    internal HttpStatusCode? AuthorizeStatus { get; set; }

    /// <summary>Gets or sets how the provider flow ends: <c>flow</c> (the default), <c>direct</c> (the authorization endpoint redirects straight to the callback), <c>chain</c> (the flow redirects through a second executor), <c>html</c> (the flow answers a page) or <c>elsewhere</c> (a challenge points off the callback).</summary>
    internal string ProviderFlow { get; set; } = "flow";

    /// <summary>Gets or sets a value indicating whether the discovery document is not JSON.</summary>
    internal bool DiscoveryIsHtml { get; set; }

    /// <summary>Gets or sets a status that the sign-in flow answers on its first request instead of a challenge.</summary>
    internal HttpStatusCode? FlowStatus { get; set; }

    /// <summary>Gets or sets where the sign-in flow redirects on its first request instead of a challenge.</summary>
    internal string? FlowRedirect { get; set; }

    /// <summary>Gets or sets a value indicating whether identification also asks for the password.</summary>
    internal bool Combined { get; set; }

    /// <summary>Gets or sets a value indicating whether the flow asks for a stage that this check never answers.</summary>
    internal bool UnknownStage { get; set; }

    /// <summary>Gets or sets a value indicating whether the flow never ends.</summary>
    internal bool Endless { get; set; }

    /// <summary>Gets or sets the number of requests after which the server stops answering; zero never stops it.</summary>
    internal int DownAfter { get; set; }

    /// <summary>Gets or sets a value indicating whether forward authentication does not answer.</summary>
    internal bool ForwardDown { get; set; }

    /// <summary>Gets or sets where the default invalidation path redirects.</summary>
    internal string InvalidationPath { get; set; } = "/if/flow/default-invalidation-flow/";

    /// <summary>Gets or sets how the ID token is shaped: <c>valid</c>, <c>array</c>, <c>garbage</c>, <c>base64</c>, <c>noexp</c>, <c>expired</c>, <c>azp</c> or <c>issuer</c>.</summary>
    internal string IdToken { get; set; } = "valid";

    /// <summary>Gets or sets a status that user info answers instead of the user.</summary>
    internal HttpStatusCode? UserInfoStatus { get; set; }

    /// <summary>Gets or sets the user name that user info reports, or <see langword="null"/> for the session's own.</summary>
    internal string? UserInfoUser { get; set; }

    /// <summary>Gets or sets the body of the token answer, or <see langword="null"/> for the issued tokens.</summary>
    internal string? TokenBody { get; set; }

    /// <summary>Gets or sets the discovery status.</summary>
    internal HttpStatusCode DiscoveryStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets or sets the token endpoint that discovery names.</summary>
    internal string TokenEndpoint { get; set; } = Origin + "/application/o/token/";

    /// <summary>Gets or sets the state that the callback carries, or <see langword="null"/> for the request's own.</summary>
    internal string? CallbackState { get; set; }

    /// <summary>Gets or sets the query that replaces the callback's code and state.</summary>
    internal string? CallbackQuery { get; set; }

    /// <summary>Gets or sets the path of the callback.</summary>
    internal string CallbackPath { get; set; } = "/callback";

    /// <summary>Gets or sets the status of the session's identity answer.</summary>
    internal HttpStatusCode MeStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets or sets a body that discovery answers with status 200 instead of its own, or <see langword="null"/>.</summary>
    internal string? DiscoveryBody { get; set; }

    /// <summary>Gets or sets a status that forward authentication answers, or <see langword="null"/> for the admission.</summary>
    internal HttpStatusCode? ForwardStatus { get; set; }

    /// <summary>Gets or sets the user name that forward authentication names, or <see langword="null"/> for none.</summary>
    internal string? ForwardUser { get; set; } = "tester";

    /// <summary>Gets or sets a value indicating whether the authenticator stage is asked twice.</summary>
    internal bool RepeatSecondStage { get; set; }

    /// <summary>Gets or sets a body that the first executor read answers with status 200, or <see langword="null"/>.</summary>
    internal string? ExecutorBody { get; set; }

    /// <summary>Gets or sets the status of the authorization answer that carries a location.</summary>
    internal HttpStatusCode AuthorizeRedirectCode { get; set; } = HttpStatusCode.Found;

    /// <summary>Gets or sets a value indicating whether the authorization answer carries no location.</summary>
    internal bool AuthorizeNoLocation { get; set; }

    /// <summary>Gets or sets how many own flow executors the provider flow passes through before the callback.</summary>
    internal int ChainHops { get; set; }

    /// <summary>Gets or sets the status of the token answer when <see cref="TokenBody"/> is set.</summary>
    internal HttpStatusCode TokenStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets the number of POST requests that were answered.</summary>
    internal int Posts => Requests.Count(static request => request.Method == "POST");

    /// <summary>Gets a value indicating whether a session is open.</summary>
    internal bool SignedIn { get; private set; }

    /// <summary>Answers one request.</summary>
    internal async Task<HttpResponseMessage> Handle(HttpRequestMessage request)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync().ConfigureAwait(false);
        return Respond(request, body);
    }

    private HttpResponseMessage Respond(HttpRequestMessage request, string body)
    {
        var path = request.RequestUri!.AbsolutePath;
        Requests.Add((request.Method.Method, path));
        Captured.Add(CapturedRequest.From(request, body));
        if (Down || (DownAfter > 0 && Requests.Count > DownAfter))
        {
            throw new HttpRequestException("connection refused");
        }

        if (path == "/flows/-/default/authentication/")
        {
            return NoFlow ? Json(HttpStatusCode.OK, "{}") : Redirect("/if/flow/default-authentication-flow/");
        }

        if (path == "/flows/-/default/invalidation/")
        {
            return Redirect(InvalidationPath);
        }

        if (path.StartsWith("/api/v3/flows/executor/", StringComparison.Ordinal))
        {
            return Executor(request, path, body);
        }

        return Resource(request, path, body);
    }

    private HttpResponseMessage Resource(HttpRequestMessage request, string path, string body)
    {
        return path switch
        {
            "/api/v3/core/users/me/" => SignedIn ? Json(MeStatus, new JsonObject { ["user"] = new JsonObject { ["username"] = Reported } }.ToJsonString()) : Json(HttpStatusCode.Forbidden, "{}"),
            "/application/o/app-one/.well-known/openid-configuration" when DiscoveryIsHtml => Json(HttpStatusCode.OK, "<html>"),
            "/application/o/app-one/.well-known/openid-configuration" when DiscoveryBody is { } text => Json(HttpStatusCode.OK, text),
            "/application/o/app-one/.well-known/openid-configuration" => Json(DiscoveryStatus, new JsonObject { ["issuer"] = Issuer, ["token_endpoint"] = TokenEndpoint }.ToJsonString()),
            "/application/o/authorize/" when AuthorizeStatus is { } failure => Json(failure, "{}"),
            "/application/o/authorize/" => Authorize(request.RequestUri!.Query),
            "/application/o/token/" => Token(request, body),
            "/application/o/userinfo/" when UserInfoStatus is { } status => Json(status, new JsonObject { ["preferred_username"] = Reported, ["sub"] = "subject-one" }.ToJsonString()),
            "/application/o/userinfo/" => request.Headers.Authorization?.Parameter == "access-value" ? Json(HttpStatusCode.OK, new JsonObject { ["preferred_username"] = UserInfoUser ?? Reported, ["sub"] = "subject-one" }.ToJsonString()) : Json(HttpStatusCode.Unauthorized, "{}"),
            "/outpost.goauthentik.io/auth/caddy" when ForwardDown => throw new HttpRequestException("connection refused"),
            "/outpost.goauthentik.io/auth/caddy" => ForwardAuth(),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        };
    }

    private HttpResponseMessage ForwardAuth()
    {
        var response = new HttpResponseMessage(ForwardStatus ?? (ForwardAdmits ? HttpStatusCode.OK : HttpStatusCode.Unauthorized));
        if ((ForwardAdmits || ForwardStatus is not null) && ForwardUser is { } name)
        {
            response.Headers.Add("X-Authentik-Username", name == "tester" ? Reported : name);
        }

        return response;
    }

    private HttpResponseMessage Executor(HttpRequestMessage request, string path, string content)
    {
        if (IsProviderPath(path))
        {
            return ProviderExecutor(path);
        }

        return SignInExecutor(request, content);
    }

    private static bool IsProviderPath(string path)
        => path.EndsWith("/default-invalidation-flow/", StringComparison.Ordinal)
            || path.Contains("/hop-", StringComparison.Ordinal)
            || path.EndsWith("/second-executor/", StringComparison.Ordinal)
            || path.EndsWith("/default-provider-authorization-implicit-consent/", StringComparison.Ordinal);

    private HttpResponseMessage ProviderExecutor(string path)
    {
        if (path.EndsWith("/default-invalidation-flow/", StringComparison.Ordinal))
        {
            SignedIn = SignedIn && SessionSurvives;
            var ended = Json(HttpStatusCode.OK, """{"component":"xak-flow-redirect","to":"/"}""");
            ended.Headers.Add("Set-Cookie", "authentik_session=; Path=/; Max-Age=0");
            return ended;
        }

        if (path.Contains("/hop-", StringComparison.Ordinal))
        {
            var hop = int.Parse(path.Split("/hop-")[1].TrimEnd('/'), System.Globalization.CultureInfo.InvariantCulture);
            return Redirect(hop < ChainHops ? $"/api/v3/flows/executor/hop-{hop + 1}/" : "/api/v3/flows/executor/second-executor/");
        }

        if (path.EndsWith("/second-executor/", StringComparison.Ordinal))
        {
            return Redirect("https://app.test/callback?code=code-value&state=" + Uri.EscapeDataString(authorizationState));
        }

        return ProviderFlowAnswer();
    }

    private HttpResponseMessage ProviderFlowAnswer()
    {
        var target = $"https://app.test{CallbackPath}?" + (CallbackQuery?.Replace("{state}", Uri.EscapeDataString(authorizationState), StringComparison.Ordinal) ?? $"code=code-value&state={Uri.EscapeDataString(CallbackState ?? authorizationState)}");
        return ProviderFlow switch
        {
            "chain" when ChainHops > 0 => Redirect("/api/v3/flows/executor/hop-1/"),
            "chain" => Redirect("/api/v3/flows/executor/second-executor/"),
            "foreign" => Redirect("https://other.test/api/v3/flows/executor/x/"),
            "ownother" => Redirect("/somewhere/"),
            "emptyerrors" => Json(HttpStatusCode.OK, RedirectChallenge(target, new JsonObject()).ToJsonString()),
            "errors" => Json(HttpStatusCode.OK, RedirectChallenge(target, new JsonObject { ["x"] = new JsonArray() }).ToJsonString()),
            "noto" => Json(HttpStatusCode.OK, """{"component":"xak-flow-redirect"}"""),
            "status500" => Json(HttpStatusCode.InternalServerError, RedirectChallenge(target, null).ToJsonString()),
            "html" => Json(HttpStatusCode.OK, "<html>"),
            "elsewhere" => Json(HttpStatusCode.OK, RedirectChallenge("https://other.test/callback?code=code-value&state=" + Uri.EscapeDataString(authorizationState), null).ToJsonString()),
            _ => Json(HttpStatusCode.OK, ConsentRequired ? """{"component":"ak-stage-consent"}""" : RedirectChallenge(target, null).ToJsonString())
        };
    }

    private static JsonObject RedirectChallenge(string target, JsonObject? errors)
    {
        var challenge = new JsonObject { ["component"] = "xak-flow-redirect" };
        if (errors is not null)
        {
            challenge["response_errors"] = errors;
        }

        challenge["to"] = target;
        return challenge;
    }

    private HttpResponseMessage SignInExecutor(HttpRequestMessage request, string content)
    {
        var components = Combined ? [stages[0], stages[^1]] : SecondStage is null ? stages[..2] : RepeatSecondStage ? new List<string>([.. stages, stages[^1]]) : stages;
        if (request.Method == HttpMethod.Get && stage == 0 && (ExecutorBody is not null || FlowStatus is not null || FlowRedirect is not null))
        {
            return FirstRead();
        }

        return request.Method == HttpMethod.Post ? Post(request, content, components) : Next(components);
    }

    private HttpResponseMessage Next(List<string> components)
        => Challenge(UnknownStage ? "ak-stage-consent" : components[stage], failed: false, combined: Combined && stage == 0);

    private HttpResponseMessage FirstRead()
    {
        if (ExecutorBody is { } executorBody)
        {
            return Json(HttpStatusCode.OK, executorBody, csrf: true);
        }

        return FlowStatus is { } status ? Json(status, "{}") : Redirect(FlowRedirect!);
    }

    private HttpResponseMessage Post(HttpRequestMessage request, string content, List<string> components)
    {
        if (request.Headers.GetValues("X-authentik-CSRF").Single() != "csrf-value")
        {
            return Json(HttpStatusCode.Forbidden, "{}");
        }

        if (!Accepts(components[stage], JsonNode.Parse(content)!.AsObject()))
        {
            return Challenge(components[stage], failed: true);
        }

        stage++;
        if (Endless)
        {
            stage = 0;
            return Challenge(components[0], failed: false);
        }

        if (stage != components.Count)
        {
            return Next(components);
        }

        SignedIn = true;
        stage = 0;
        return Json(HttpStatusCode.OK, """{"component":"xak-flow-redirect","to":"/"}""", signedIn: true);
    }

    private bool Accepts(string component, JsonObject body)
        => component switch
        {
            "ak-stage-identification" => body["uid_field"]?.GetValue<string>() == "tester" && (!Combined || body["password"]?.GetValue<string>() == Password),
            "ak-stage-password" => body["password"]?.GetValue<string>() == Password,
            _ => body["code"]?.GetValue<string>() == RecoveryTotp.Code(TotpSecret, now)
        };

    private static HttpResponseMessage Challenge(string component, bool failed, bool combined = false)
    {
        var challenge = new JsonObject { ["component"] = component };
        if (combined)
        {
            challenge["password_fields"] = true;
        }

        if (failed)
        {
            challenge["response_errors"] = new JsonObject { ["non_field_errors"] = new JsonArray(new JsonObject { ["string"] = "Invalid" }) };
        }

        return Json(HttpStatusCode.OK, challenge.ToJsonString(), csrf: true);
    }

    private HttpResponseMessage Authorize(string query)
    {
        var values = AuthentikAuthorization.Parameters(new Uri(Origin + "/x" + query).Query);
        authorizationState = values.GetValueOrDefault("state", string.Empty);
        authorizationNonce = values.GetValueOrDefault("nonce", string.Empty);
        return AuthorizeNoLocation ? new HttpResponseMessage(AuthorizeRedirectCode) : Redirect("/if/flow/default-provider-authorization-implicit-consent/", AuthorizeRedirectCode);
    }

    private HttpResponseMessage Token(HttpRequestMessage request, string content)
    {
        var form = content.Split('&').Select(static pair => pair.Split('=', 2)).ToDictionary(static pair => pair[0], static pair => Uri.UnescapeDataString(pair[1]), StringComparer.Ordinal);
        if (TokenRefused || form["client_secret"] != ClientSecret || form["code"] != "code-value" || request.Headers.Contains("Cookie"))
        {
            return Json(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""");
        }

        if (TokenBody is not null)
        {
            return Json(TokenStatus, TokenBody);
        }

        var claims = new JsonObject
        {
            ["iss"] = IdToken == "issuer" ? "https://auth.test/other/" : Issuer,
            ["aud"] = IdToken switch
            {
                "array" => new JsonArray("client-one"),
                "audother" => "client-other",
                "audtwo" => new JsonArray("client-one", "client-other"),
                "audnum" => 5,
                _ => "client-one"
            },
            ["sub"] = "subject-one",
            ["nonce"] = WrongNonce ? "other" : authorizationNonce,
            ["exp"] = IdToken == "expired" ? now.ToUnixTimeSeconds() - 5 : now.ToUnixTimeSeconds() + 300
        };
        if (IdToken == "noexp")
        {
            claims.Remove("exp");
        }

        if (IdToken == "azp")
        {
            claims["azp"] = "client-other";
        }

        var payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(claims.ToJsonString())).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var idToken = IdToken switch
        {
            "garbage" => "not-a-token",
            "badjson" => "header." + Convert.ToBase64String(Encoding.UTF8.GetBytes("not json")).TrimEnd('=') + ".signature",
            "base64" => "header.@@@.signature",
            _ => $"header.{payload}.signature"
        };
        return Json(HttpStatusCode.OK, new JsonObject { ["access_token"] = "access-value", ["id_token"] = idToken }.ToJsonString());
    }

    private static HttpResponseMessage Redirect(string location, HttpStatusCode status = HttpStatusCode.Found)
    {
        var response = new HttpResponseMessage(status);
        response.Headers.Location = new Uri(location, UriKind.RelativeOrAbsolute);
        return response;
    }

    private static HttpResponseMessage Json(HttpStatusCode status, string body, bool csrf = false, bool signedIn = false)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        if (csrf)
        {
            response.Headers.Add("Set-Cookie", "authentik_csrf=csrf-value; Path=/");
        }

        if (signedIn)
        {
            response.Headers.Add("Set-Cookie", "authentik_session=session-value; Path=/");
        }

        return response;
    }
}
