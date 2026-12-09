using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Forgejo with health, a sign-in page, a bearer-protected metrics endpoint and Basic authentication on the user endpoint.</summary>
internal sealed class FakeForgejoSignIn
{
    private readonly Dictionary<string, string> users = new(StringComparer.Ordinal);

    /// <summary>Gets the requests that reached the server, with the method and the path.</summary>
    internal List<(string Method, string Path)> Requests { get; } = [];

    /// <summary>Gets or sets a value indicating whether the server does not answer.</summary>
    internal bool Down { get; set; }

    /// <summary>Gets or sets a value indicating whether the health endpoint answers an ingress error page with status 200.</summary>
    internal bool HealthIsHtml { get; set; }

    /// <summary>Gets or sets a value indicating whether the sign-in page links the identity provider source.</summary>
    internal bool OffersSource { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the sign-in page links local registration.</summary>
    internal bool OffersRegistration { get; set; }

    /// <summary>Gets or sets a value indicating whether the sign-in page redirects to a login page instead of serving.</summary>
    internal bool LoginRedirects { get; set; }

    /// <summary>Gets or sets a value indicating whether anonymous visitors may read the metrics.</summary>
    internal bool MetricsOpen { get; set; }

    /// <summary>Gets or sets a value indicating whether two-factor authentication is on, so Basic authentication is refused.</summary>
    internal bool TwoFactor { get; set; }

    /// <summary>Gets or sets the login that the user endpoint reports, whoever authenticated.</summary>
    internal string? ReportedLogin { get; set; }

    /// <summary>Adds an account.</summary>
    internal void AddUser(string name, string password) => users[name] = password;

    /// <summary>Changes the password of an account.</summary>
    internal void ChangePassword(string name, string password) => users[name] = password;

    /// <summary>Answers one request.</summary>
    internal HttpResponseMessage Handle(HttpRequestMessage request)
    {
        Requests.Add((request.Method.Method, request.RequestUri!.AbsolutePath));
        if (Down)
        {
            throw new HttpRequestException("connection refused");
        }

        return request.RequestUri.AbsolutePath switch
        {
            "/api/healthz" => Text(HealthIsHtml ? "<html>Bad Gateway</html>" : """{"status":"pass"}""", HealthIsHtml ? "text/html" : "application/json"),
            "/user/login" when LoginRedirects => Redirect("https://sso.test/login"),
            "/user/login" => Text($"<html>{(OffersSource ? "<a href=\"/user/oauth2/idp\">idp</a>" : string.Empty)}{(OffersRegistration ? "<a href=\"/user/sign_up\">register</a>" : string.Empty)}</html>", "text/html"),
            "/metrics" => MetricsOpen ? Text("# metrics", "text/plain") : new(HttpStatusCode.Unauthorized),
            "/api/v1/user" => User(request),
            _ => new(HttpStatusCode.NotFound)
        };
    }

    private HttpResponseMessage User(HttpRequestMessage request)
    {
        var parameter = request.Headers.Authorization?.Parameter;
        var pair = parameter is null ? [] : Encoding.UTF8.GetString(Convert.FromBase64String(parameter)).Split(':', 2);
        if (TwoFactor || pair.Length != 2 || !users.TryGetValue(pair[0], out var password) || password != pair[1])
        {
            return new(HttpStatusCode.Unauthorized);
        }

        return Text(new JsonObject { ["login"] = ReportedLogin ?? pair[0] }.ToJsonString(), "application/json");
    }

    private static HttpResponseMessage Redirect(string location)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.TryAddWithoutValidation("Location", location);
        return response;
    }

    private static HttpResponseMessage Text(string body, string type) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, type) };
}
