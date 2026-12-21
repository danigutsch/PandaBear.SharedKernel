using System.Net;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory Radicale behind an ingress: htpasswd-style accounts, per-home collections, a shared collection and a link into it.</summary>
internal sealed class FakeRadicale
{
    private readonly Dictionary<string, string> accounts = new(StringComparer.Ordinal);

    /// <summary>Gets the requests that reached the server, with the method, path and whether a credential was sent.</summary>
    public List<(string Method, string Path, bool Credentialed)> Requests { get; } = [];

    /// <summary>Gets the collections that exist inside every home.</summary>
    public List<string> Collections { get; } = ["appointments"];

    /// <summary>Gets or sets a value indicating whether anonymous requests are answered with 200.</summary>
    public bool AuthOff { get; set; }

    /// <summary>Gets or sets a status that replaces the anonymous answer, or <see langword="null"/>.</summary>
    public HttpStatusCode? AnonymousStatus { get; set; }

    /// <summary>Gets or sets the <c>Location</c> of the discovery redirect, or <see langword="null"/> for an answer that is not a redirect.</summary>
    public string? WellKnown { get; set; } = "/";

    /// <summary>Gets or sets a value indicating whether the link in each home resolves to the shared collection and so serves the canary.</summary>
    public bool LinkResolves { get; set; } = true;

    /// <summary>Gets or sets a path that answers 404 to an authenticated PROPFIND.</summary>
    public string? Missing { get; set; }

    /// <summary>Gets or sets a path whose connection fails.</summary>
    public string? Broken { get; set; }

    /// <summary>Gets or sets a value indicating whether no connection can be made.</summary>
    public bool Down { get; set; }

    /// <summary>Adds an account.</summary>
    /// <param name="user">The user.</param>
    /// <param name="password">The password.</param>
    public void AddAccount(string user, string password) => accounts[user] = password;

    /// <summary>Answers one request.</summary>
    /// <param name="request">The request.</param>
    public HttpResponseMessage Handle(HttpRequestMessage request)
    {
        var path = request.RequestUri!.AbsolutePath;
        var login = Login(request);
        Requests.Add((request.Method.Method, path, request.Headers.Authorization is not null));
        if (Down || path == Broken)
        {
            throw new HttpRequestException("connection refused");
        }

        if (path == "/.well-known/caldav")
        {
            var redirect = new HttpResponseMessage(WellKnown is null ? HttpStatusCode.OK : HttpStatusCode.Redirect);
            redirect.Headers.TryAddWithoutValidation("Location", WellKnown ?? "/");
            return redirect;
        }

        if (request.Headers.Authorization is null)
        {
            return new(AnonymousStatus ?? (AuthOff ? HttpStatusCode.OK : HttpStatusCode.Unauthorized));
        }

        return login is null ? new(HttpStatusCode.Unauthorized) : Authenticated(request.Method.Method, path, login);
    }

    private HttpResponseMessage Authenticated(string method, string path, string user)
    {
        if (method == "GET")
        {
            return new(LinkResolves && path == $"/{user}/family/restore-canary.ics" ? HttpStatusCode.OK : HttpStatusCode.NotFound);
        }

        var known = path == $"/{user}/" || path == $"/{user}/family/" || path == "/shared/family/" || Collections.Any(name => path == $"/{user}/{name}/");
        return new(known && path != Missing ? (HttpStatusCode)207 : HttpStatusCode.NotFound);
    }

    private string? Login(HttpRequestMessage request)
    {
        if (request.Headers.Authorization is not { Scheme: "Basic", Parameter: { } encoded })
        {
            return null;
        }

        var text = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
        var split = text.IndexOf(':', StringComparison.Ordinal);
        return split > 0 && accounts.TryGetValue(text[..split], out var password) && password == text[(split + 1)..] ? text[..split] : null;
    }
}
