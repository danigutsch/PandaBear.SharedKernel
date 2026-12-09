using System.Net;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory ntfy server with deny-all access, per-user read grants and the two read-only endpoints the tool uses.</summary>
internal sealed class FakeNtfy
{
    private readonly Dictionary<string, (string Password, string Role)> users = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HashSet<string>> grants = new(StringComparer.Ordinal);
    private readonly HashSet<string> openTopics = new(StringComparer.Ordinal);

    /// <summary>Gets the requests that reached the server, with the method, path and whether a credential was sent.</summary>
    internal List<(string Method, string Path, bool Credentialed)> Requests { get; } = [];

    /// <summary>Gets or sets a status that replaces every answer.</summary>
    internal HttpStatusCode? Forced { get; set; }

    /// <summary>Gets or sets a body that replaces every successful answer.</summary>
    internal string? Body { get; set; }

    /// <summary>Gets or sets the user name the account endpoint reports, whoever authenticated.</summary>
    internal string? ReportedUser { get; set; }

    /// <summary>Gets or sets a value indicating whether the server never answers until the request is cancelled.</summary>
    internal bool Hang { get; set; }

    /// <summary>Gets or sets a value indicating whether the connection fails.</summary>
    internal bool Refuse { get; set; }

    /// <summary>Adds a user with a password and a role.</summary>
    internal void AddUser(string name, string password, string role = "user") => users[name] = (password, role);

    /// <summary>Removes a user, as <c>ntfy user del</c> does.</summary>
    internal void RemoveUser(string name) => users.Remove(name);

    /// <summary>Changes a user's password.</summary>
    internal void ChangePassword(string name, string password) => users[name] = (password, users[name].Role);

    /// <summary>Grants a user read access to a topic.</summary>
    internal void Grant(string user, string topic)
    {
        if (!grants.TryAdd(user, [topic]))
        {
            grants[user].Add(topic);
        }
    }

    /// <summary>Withdraws a user's read access to a topic.</summary>
    internal void Revoke(string user, string topic) => grants[user].Remove(topic);

    /// <summary>Lets anonymous visitors read a topic.</summary>
    internal void Open(string topic) => openTopics.Add(topic);

    /// <summary>Closes a topic to anonymous visitors again.</summary>
    internal void Close(string topic) => openTopics.Remove(topic);

    /// <summary>Answers one request.</summary>
    internal async Task<HttpResponseMessage> Handle(HttpRequestMessage request, CancellationToken ct)
    {
        var header = request.Headers.Authorization;
        Requests.Add((request.Method.Method, request.RequestUri!.PathAndQuery, header is not null));
        if (Refuse)
        {
            throw new HttpRequestException("connection refused");
        }

        if (Hang)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }

        if (Forced is { } status)
        {
            return Reply(status, "{}");
        }

        var who = Authenticate(header?.Parameter, out var rejected);
        if (rejected)
        {
            return Reply(HttpStatusCode.Unauthorized, """{"code":40101}""");
        }

        var path = request.RequestUri.AbsolutePath;
        if (path == "/v1/account")
        {
            return Reply(HttpStatusCode.OK, Body ?? (who is null ? """{"role":"anonymous"}""" : $$"""{"username":"{{ReportedUser ?? who}}","role":"{{users[who].Role}}"}"""));
        }

        var topic = path.Trim('/').Split('/')[0];
        var allowed = who is null ? openTopics.Contains(topic) : users[who].Role == "admin" || (grants.TryGetValue(who, out var topics) && topics.Contains(topic));
        return allowed ? Reply(HttpStatusCode.OK, Body ?? """{"success":true}""") : Reply(HttpStatusCode.Forbidden, """{"code":40301}""");
    }

    private string? Authenticate(string? parameter, out bool rejected)
    {
        rejected = false;
        if (parameter is null)
        {
            return null;
        }

        var pair = Encoding.UTF8.GetString(Convert.FromBase64String(parameter)).Split(':', 2);
        if (users.TryGetValue(pair[0], out var user) && user.Password == pair[1])
        {
            return pair[0];
        }

        rejected = true;
        return null;
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string json)
        => new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
}
