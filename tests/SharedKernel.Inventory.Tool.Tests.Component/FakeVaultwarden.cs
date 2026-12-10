using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Vaultwarden with the answers that the smoke check reads: liveness, framing headers, the served domain, single sign-on and registration.</summary>
internal sealed class FakeVaultwarden
{
    /// <summary>The token that prevalidate and a registration issue, which must never reach a transcript.</summary>
    internal const string IssuedToken = "issued-jwt-token-value";

    /// <summary>Gets the requests that reached the server, with the method and the path.</summary>
    internal List<(string Method, string Path)> Requests { get; } = [];

    /// <summary>Gets every request in full.</summary>
    internal List<CapturedRequest> Captured { get; } = [];

    /// <summary>Gets or sets a value indicating whether the server does not answer.</summary>
    internal bool Down { get; set; }

    /// <summary>Gets or sets a value indicating whether single sign-on is on.</summary>
    internal bool Sso { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether registration is open.</summary>
    internal bool Signups { get; set; }

    /// <summary>Gets or sets the answer to a refused registration.</summary>
    internal string RefusalBody { get; set; } = """{"message":"Registration not allowed or user already exists"}""";

    /// <summary>Gets or sets the status of a refused registration.</summary>
    internal HttpStatusCode RefusalStatus { get; set; } = HttpStatusCode.BadRequest;

    /// <summary>Gets or sets the <c>X-Frame-Options</c> header of every path but the connector; <see langword="null"/> sends none.</summary>
    internal string? FrameGuard { get; set; } = "DENY";

    /// <summary>Gets or sets the <c>X-Frame-Options</c> header of the connector page; <see langword="null"/> sends none.</summary>
    internal string? ConnectorGuard { get; set; }

    /// <summary>Gets or sets the status of the root page.</summary>
    internal HttpStatusCode RootStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets or sets the status of the connector page.</summary>
    internal HttpStatusCode ConnectorStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets or sets the domain that the server serves and builds the WebAuthn rp_id from.</summary>
    internal string Domain { get; set; } = "https://vault.test";

    /// <summary>Gets or sets a value indicating whether the configuration answer is not JSON.</summary>
    internal bool ConfigIsHtml { get; set; }

    /// <summary>Gets or sets a failure status for the single sign-on probe; <see langword="null"/> answers from <see cref="Sso"/>.</summary>
    internal HttpStatusCode? SsoStatus { get; set; }

    /// <summary>Gets or sets a body that the single sign-on probe answers instead of its own, or <see langword="null"/>.</summary>
    internal string? SsoBody { get; set; }

    /// <summary>Gets or sets the status of the liveness endpoint.</summary>
    internal HttpStatusCode AliveStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Answers one request.</summary>
    /// <param name="request">The request.</param>
    /// <param name="body">The already-read request body.</param>
    internal HttpResponseMessage Handle(HttpRequestMessage request, string body)
    {
        Requests.Add((request.Method.Method, request.RequestUri!.AbsolutePath));
        Captured.Add(CapturedRequest.From(request, body));
        if (Down)
        {
            throw new HttpRequestException("connection refused");
        }

        return request.RequestUri.AbsolutePath switch
        {
            "/alive" => new(AliveStatus) { Content = new StringContent("\"2026-01-01T00:00:00Z\"") },
            "/" => Page(RootStatus, FrameGuard),
            "/webauthn-connector.html" => Page(ConnectorStatus, ConnectorGuard),
            "/api/config" => Text(ConfigIsHtml ? "<html>502</html>" : new JsonObject { ["environment"] = new JsonObject { ["vault"] = Domain, ["sso"] = string.Empty } }.ToJsonString(), ConfigIsHtml ? "text/html" : "application/json"),
            "/identity/sso/prevalidate" when SsoStatus is { } failure => Text("<html>bad gateway</html>", "text/html", failure),
            "/identity/sso/prevalidate" when SsoBody is { } replacement => Text(replacement, "application/json"),
            "/identity/sso/prevalidate" => Sso ? Text($$"""{"token":"{{IssuedToken}}"}""", "application/json") : Text("""{"message":"SSO sign-in is not available"}""", "application/json", HttpStatusCode.BadRequest),
            "/identity/accounts/register/send-verification-email" when request.Method == HttpMethod.Post => Signups ? Text(IssuedToken, "text/plain") : Text(RefusalBody, "application/json", RefusalStatus),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        };
    }

    private static HttpResponseMessage Page(HttpStatusCode status, string? frameGuard)
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent("<html>vault</html>", Encoding.UTF8, "text/html") };
        if (frameGuard is not null)
        {
            response.Headers.TryAddWithoutValidation("X-Frame-Options", frameGuard);
        }

        return response;
    }

    private static HttpResponseMessage Text(string body, string type, HttpStatusCode status = HttpStatusCode.OK)
        => new(status) { Content = new StringContent(body, Encoding.UTF8, type) };
}
