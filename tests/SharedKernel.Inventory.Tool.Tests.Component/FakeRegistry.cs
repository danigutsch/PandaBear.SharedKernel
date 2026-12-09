using System.Net;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>An in-memory OCI distribution registry that serves manifest digests by tag, optionally behind a token challenge, and records every request it receives.</summary>
internal sealed class FakeRegistry
{
    /// <summary>The token that the realm hands out; no transcript may contain it.</summary>
    internal const string Token = "anonymous-secret-token";

    private readonly Dictionary<string, string> served = new(StringComparer.Ordinal);
    private readonly HashSet<string> refused = new(StringComparer.Ordinal);

    /// <summary>Gets each request as <c>METHOD url</c>, with <c> auth</c> when it carried a bearer token and <c> accept=...</c> when it asked for media types.</summary>
    internal List<string> Requests { get; } = [];

    /// <summary>Gets or sets whether <c>/v2/</c> answers with a bearer challenge, and manifests need the token.</summary>
    internal bool RequireToken { get; set; }

    /// <summary>Gets or sets the realm that the challenge names.</summary>
    internal string Realm { get; set; } = "https://auth.example.test/token";

    /// <summary>Gets or sets how the digest is sent: <c>docker</c>, <c>etag</c>, <c>weak</c> or <c>none</c>.</summary>
    internal string DigestHeader { get; set; } = "docker";

    /// <summary>Gets or sets whether the token answer is larger than the tool accepts.</summary>
    internal bool OversizedToken { get; set; }

    /// <summary>Gets or sets whether the registry never answers, so that only the deadline ends the request.</summary>
    internal bool Silent { get; set; }

    /// <summary>Gets or sets a status for <c>/v2/</c> that replaces the default answer, or zero.</summary>
    internal int PingStatus { get; set; }

    /// <summary>Gets or sets a status that every manifest request is answered with, or zero.</summary>
    internal int ManifestStatus { get; set; }

    /// <summary>Gets or sets the complete <c>WWW-Authenticate</c> value, or <see langword="null"/> for the bearer challenge.</summary>
    internal string? ChallengeHeader { get; set; }

    /// <summary>Gets or sets the body that the realm answers with, or <see langword="null"/> for a token.</summary>
    internal string? TokenBody { get; set; }

    /// <summary>Gets or sets the status that the realm answers with.</summary>
    internal HttpStatusCode TokenStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Gets or sets a text; a request whose URL contains it is never answered.</summary>
    internal string? SilentContaining { get; set; }

    /// <summary>Gets or sets what runs when a request arrives, before it is answered.</summary>
    internal Action? OnRequest { get; set; }

    /// <summary>Serves a digest for a tag.</summary>
    /// <param name="reference">The host and path of the repository, <c>host/path</c>.</param>
    /// <param name="tag">The tag.</param>
    /// <param name="digest">The digest.</param>
    internal void Serve(string reference, string tag, string digest) => served[$"{reference}:{tag}"] = digest;

    /// <summary>Makes a tag answer with a status that is not success.</summary>
    internal void Refuse(string reference, string tag) => refused.Add($"{reference}:{tag}");

    /// <summary>Opens a transport that answers from what was served.</summary>
    internal HttpMessageHandler Open() => new DelegateHttpMessageHandler(async (request, ct) =>
    {
        var authorized = request.Headers.Authorization?.ToString() == "Bearer " + Token;
        Requests.Add($"{request.Method} {request.RequestUri}{(authorized ? " auth" : string.Empty)}{(request.Headers.Accept.Count > 0 ? " accept=" + request.Headers.Accept : string.Empty)}");
        OnRequest?.Invoke();
        if (Silent || (SilentContaining is not null && request.RequestUri!.AbsoluteUri.Contains(SilentContaining, StringComparison.Ordinal)))
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, ct).ConfigureAwait(false);
        }

        return Answer(request, authorized);
    });

    private HttpResponseMessage Answer(HttpRequestMessage request, bool authorized)
    {
        var uri = request.RequestUri!;
        if (uri.AbsoluteUri.StartsWith(Realm, StringComparison.Ordinal))
        {
            return new(TokenStatus) { Content = new StringContent(TokenBody ?? (OversizedToken ? "{\"token\":\"" + new string('x', 70_000) + "\"}" : $"{{\"token\":\"{Token}\"}}")) };
        }

        if (uri.AbsolutePath == "/v2/")
        {
            var ping = new HttpResponseMessage(PingStatus != 0 ? (HttpStatusCode)PingStatus : RequireToken ? HttpStatusCode.Unauthorized : HttpStatusCode.OK);
            if (RequireToken && PingStatus == 0)
            {
                ping.Headers.TryAddWithoutValidation("WWW-Authenticate", ChallengeHeader ?? $"Bearer realm=\"{Realm}\",service=\"{uri.Authority}\"");
            }

            return ping;
        }

        var parts = uri.AbsolutePath.Split("/manifests/");
        var key = $"{uri.Authority}/{parts[0][4..]}:{parts[1]}";
        if (RequireToken && !authorized)
        {
            return new(HttpStatusCode.Unauthorized);
        }

        if (ManifestStatus != 0)
        {
            return new((HttpStatusCode)ManifestStatus);
        }

        if (!served.TryGetValue(key, out var digest) || refused.Contains(key))
        {
            return new(HttpStatusCode.NotFound);
        }

        var response = new HttpResponseMessage(HttpStatusCode.OK);
        switch (DigestHeader)
        {
            case "docker":
                response.Headers.TryAddWithoutValidation("Docker-Content-Digest", digest);
                break;
            case "etag":
                response.Headers.TryAddWithoutValidation("ETag", $"\"{digest}\"");
                break;
            case "weak":
                response.Headers.TryAddWithoutValidation("ETag", $"W/\"{digest}\"");
                break;
        }

        return response;
    }
}
