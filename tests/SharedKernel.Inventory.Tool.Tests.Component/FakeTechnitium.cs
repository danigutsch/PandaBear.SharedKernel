using System.Net;
using System.Text;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A stateful in-memory stand-in for the Technitium v15 form API: session, request log and per-path failure injection.</summary>
internal abstract class FakeTechnitium : IDisposable
{
    /// <summary>The administrator password the fake accepts.</summary>
    internal const string AdminPassword = "fixture-admin-secret";

    /// <summary>The bearer value of an administration session.</summary>
    internal const string Session = "fixture-admin-session";

    private readonly DelegateHttpMessageHandler handler;

    /// <summary>Creates a fake that serves every request through <see cref="Route"/>.</summary>
    protected FakeTechnitium() => handler = new(Handle);

    /// <summary>Gets the transport to hand to the operator.</summary>
    internal HttpMessageHandler Transport => handler;

    /// <summary>Gets every request in arrival order.</summary>
    internal List<TechnitiumRequest> Requests { get; } = [];

    /// <summary>Gets responses that replace the normal answer of a path, keyed by the path after <c>/api/</c>.</summary>
    internal Dictionary<string, (HttpStatusCode Code, string Body)> Overrides { get; } = [];

    /// <summary>Gets the paths whose requests fail with a transport error.</summary>
    internal HashSet<string> Faults { get; } = [];

    /// <summary>Gets or sets the Administration rights the signed-in account holds, as View, Modify, Delete.</summary>
    internal (bool View, bool Modify, bool Delete) Administration { get; set; }

    /// <summary>Gets or sets whether the next login is refused.</summary>
    internal bool RefuseLogin { get; set; }

    /// <summary>Gets the paths of the requests that changed state or opened a session.</summary>
    internal IEnumerable<string> Writes => Requests.Select(request => request.Path).Where(IsWrite);

    /// <inheritdoc />
    public void Dispose() => handler.Dispose();

    /// <summary>Answers an authenticated request, or returns <see langword="null"/> for an unknown path.</summary>
    protected abstract string? Route(TechnitiumRequest request);

    /// <summary>Wraps a payload in the native success envelope.</summary>
    protected static string Ok(string response = "{}") => $$"""{"status":"ok","response":{{response}}}""";

    /// <summary>Gets a native access-denied answer.</summary>
    protected static string Denied => """{"status":"error","errorMessage":"Access was denied."}""";

    private static bool IsWrite(string path)
        => path is "user/login" or "user/createToken" || path.EndsWith("/add", StringComparison.Ordinal) || path.EndsWith("/set", StringComparison.Ordinal)
            || path.EndsWith("/create", StringComparison.Ordinal) || path.EndsWith("/delete", StringComparison.Ordinal) || path.EndsWith("ReservedLease", StringComparison.Ordinal) || path == "settings/forceUpdateBlockLists";

    private async Task<HttpResponseMessage> Handle(HttpRequestMessage message, CancellationToken ct)
    {
        var body = message.Content is null ? "" : await message.Content.ReadAsStringAsync(ct);
        var form = body.Split('&', StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => Decode(pair[0]), pair => Decode(pair.ElementAtOrDefault(1) ?? ""), StringComparer.Ordinal);
        var path = message.RequestUri!.AbsolutePath["/api/".Length..];
        var request = new TechnitiumRequest(path, message.Method.Method, form, message.Headers.Authorization?.Parameter, message.RequestUri.AbsoluteUri);
        Requests.Add(request);
        if (Faults.Contains(path))
        {
            throw new HttpRequestException("private transport failure");
        }

        if (Overrides.TryGetValue(path, out var replaced))
        {
            return HttpResponseFactory.Json(replaced.Body, replaced.Code);
        }

        if (path == "user/login")
        {
            var accepted = !RefuseLogin && form.GetValueOrDefault("pass") == AdminPassword && form.GetValueOrDefault("user") == "admin";
            return HttpResponseFactory.Json(accepted ? TechnitiumLogin.Json(Session, Administration) : """{"status":"error","errorMessage":"Invalid username or password."}""");
        }

        if (path == "user/logout")
        {
            return HttpResponseFactory.Json("""{"status":"ok"}""");
        }

        var answer = Route(request);
        return answer is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
    }

    private static string Decode(string value) => Uri.UnescapeDataString(value.Replace('+', ' '));
}
