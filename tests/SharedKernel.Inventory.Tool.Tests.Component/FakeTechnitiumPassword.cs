using System.Net;
using System.Text;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Models Technitium's administrator password: login by user and password, per-session tokens and a change that needs the current value.</summary>
internal sealed class FakeTechnitiumPassword : IDisposable
{
    private readonly DelegateHttpMessageHandler handler;
    private readonly HashSet<string> sessions = new(StringComparer.Ordinal);
    private int issued;

    /// <summary>Creates a server whose administrator password is <paramref name="password"/>.</summary>
    internal FakeTechnitiumPassword(string password)
    {
        Password = password;
        handler = new(Handle);
    }

    /// <summary>Gets the transport to hand to the operator.</summary>
    internal HttpMessageHandler Transport => handler;

    /// <summary>Gets or sets the current administrator password.</summary>
    internal string Password { get; set; }

    /// <summary>Gets every request in arrival order.</summary>
    internal List<TechnitiumRequest> Requests { get; } = [];

    /// <summary>Gets the number of sessions that were opened and not closed.</summary>
    internal int OpenSessions => sessions.Count;

    /// <summary>Gets the number of logins that were refused.</summary>
    internal int Refused { get; private set; }

    /// <summary>Gets or sets whether the server rejects every change.</summary>
    internal bool RejectChange { get; set; }

    /// <summary>Gets or sets whether the server acknowledges a change without taking it.</summary>
    internal bool IgnoreChange { get; set; }

    /// <summary>Gets or sets whether the replaced password keeps working after a change.</summary>
    internal bool KeepOldWorking { get; set; }

    /// <summary>Gets the paths that fail with a transport error.</summary>
    internal HashSet<string> Faults { get; } = [];

    /// <summary>Gets a body that replaces the login answer; null keeps the native one.</summary>
    internal string? LoginBody { get; set; }

    private string? Retained { get; set; }

    /// <inheritdoc />
    public void Dispose() => handler.Dispose();

    private async Task<HttpResponseMessage> Handle(HttpRequestMessage message, CancellationToken ct)
    {
        var body = message.Content is null ? "" : await message.Content.ReadAsStringAsync(ct);
        var form = body.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => Decode(pair[0]), pair => Decode(pair.ElementAtOrDefault(1) ?? ""), StringComparer.Ordinal);
        var path = message.RequestUri!.AbsolutePath["/api/".Length..];
        Requests.Add(new(path, message.Method.Method, form, message.Headers.Authorization?.Parameter, message.RequestUri.AbsoluteUri));
        if (Faults.Contains(path))
        {
            throw new HttpRequestException("private transport failure");
        }

        return path switch
        {
            "user/login" => Login(form),
            "user/changePassword" => Change(form, message.Headers.Authorization?.Parameter),
            "user/logout" => Logout(message.Headers.Authorization?.Parameter),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound)
        };
    }

    private HttpResponseMessage Login(Dictionary<string, string> form)
    {
        if (LoginBody is not null)
        {
            return Reply(LoginBody);
        }

        if (form["user"] == "admin" && (form["pass"] == Password || (KeepOldWorking && form["pass"] == Retained)))
        {
            var token = $"fixture-session-{++issued}";
            sessions.Add(token);
            return Reply($$"""{"status":"ok","token":"{{token}}"}""");
        }

        Refused++;
        return Reply("""{"status":"error","errorMessage":"Invalid username or password."}""");
    }

    private HttpResponseMessage Change(Dictionary<string, string> form, string? token)
    {
        if (token is null || !sessions.Contains(token) || RejectChange || form["pass"] != Password)
        {
            return Reply("""{"status":"error","errorMessage":"private native text"}""");
        }

        if (!IgnoreChange)
        {
            Retained = Password;
            Password = form["newPass"];
        }

        return Reply("""{"status":"ok"}""");
    }

    private HttpResponseMessage Logout(string? token)
        => Reply(token is not null && sessions.Remove(token) ? """{"status":"ok"}""" : """{"status":"invalid-token"}""");

    private static HttpResponseMessage Reply(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
}
