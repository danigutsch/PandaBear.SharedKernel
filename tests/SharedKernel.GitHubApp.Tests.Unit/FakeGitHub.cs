using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>A fake GitHub API that records the requests and answers the calls of the App tools.</summary>
internal sealed class FakeGitHub
{
    /// <summary>Part of the fake: what it answers or records.</summary>
    public const string BaseOid = "b000000000000000000000000000000000000000";
    /// <summary>Part of the fake: what it answers or records.</summary>
    public const string Secret = "ghs_secrettoken";

    private int _commits;

    /// <summary>Part of the fake: what it answers or records.</summary>
    public FakeGitHub() => Handler = new RecordingHttpMessageHandler(Answer);

    /// <summary>Part of the fake: what it answers or records.</summary>
    public RecordingHttpMessageHandler Handler { get; }

    /// <summary>Part of the fake: what it answers or records.</summary>
    public HttpStatusCode TokenStatus { get; set; } = HttpStatusCode.Created;

    /// <summary>Part of the fake: what it answers or records.</summary>
    public string TokenBody { get; set; } = $$$"""{"token":"{{{Secret}}}"}""";

    /// <summary>Part of the fake: what it answers or records.</summary>
    public HttpStatusCode? Refusal { get; set; }

    /// <summary>Part of the fake: whether every request fails in the transport, before any answer.</summary>
    public bool Unreachable { get; set; }

    /// <summary>Part of the fake: what it answers or records.</summary>
    public string? BranchHead { get; set; }

    /// <summary>Part of the fake: what it answers or records.</summary>
    public HttpStatusCode RefStatus { get; set; } = HttpStatusCode.Created;

    /// <summary>Part of the fake: what it answers or records.</summary>
    public int? FailCommit { get; set; }

    /// <summary>Part of the fake: what it answers or records.</summary>
    public string FailedCommitAnswer { get; set; } = """{"errors":[{"type":"STALE_DATA","message":"Head branch was modified"}],"data":null}""";

    /// <summary>Part of the fake: what it answers or records.</summary>
    public string UpdateRefsAnswer { get; set; } = """{"data":{"updateRefs":{"clientMutationId":null}}}""";

    /// <summary>Part of the fake: what it answers or records.</summary>
    public HttpStatusCode UpdateRefsStatus { get; set; } = HttpStatusCode.OK;

    /// <summary>Part of the fake: what it answers or records.</summary>
    public string RepositoryIdAnswer { get; set; } = """{"data":{"repository":{"id":"R_1"}}}""";

    /// <summary>Part of the fake: what it answers or records.</summary>
    public bool Signed { get; set; } = true;

    /// <summary>Part of the fake: what it answers or records.</summary>
    public bool CoAuthorListed { get; set; } = true;

    /// <summary>Part of the fake: what it answers or records.</summary>
    public string DefaultBranchTip { get; set; } = BaseOid;

    /// <summary>Part of the fake: what it answers or records.</summary>
    public static string RemoteOid(int index) => new string('c', 39) + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Part of the fake: what it answers or records.</summary>
    public HttpClient CreateClient()
    {
        var client = new HttpClient(Handler, disposeHandler: false);
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("tests", "1"));
        return client;
    }

    /// <summary>Part of the fake: what it answers or records.</summary>
    public IReadOnlyList<CapturedHttpRequest> BranchRemovals() =>
        [.. Calls(HttpMethod.Post, "/graphql").Where(static request => request.Body!.Contains("updateRefs", StringComparison.Ordinal))];

    /// <summary>Part of the fake: what it answers or records.</summary>
    public IReadOnlyList<CapturedHttpRequest> Calls(HttpMethod method, string path) =>
        [.. Handler.Requests.Where(request => request.Method == method && request.PathAndQuery.StartsWith(path, StringComparison.Ordinal))];

    private HttpResponseMessage Answer(CapturedHttpRequest request)
    {
        if (Unreachable)
        {
            throw new HttpRequestException("connection refused " + Secret);
        }

        var path = request.PathAndQuery;
        if (path.EndsWith("/access_tokens", StringComparison.Ordinal))
        {
            return HttpResponseFactory.Json(TokenBody, TokenStatus);
        }

        if (Refusal is { } refusal)
        {
            return HttpResponseFactory.Json($$"""{"message":"bad {{Secret}}"}""", refusal);
        }

        if (path.Contains("/git/ref/heads/", StringComparison.Ordinal))
        {
            return BranchHead is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : HttpResponseFactory.Json($$$"""{"object":{"sha":"{{{BranchHead}}}"}}""");
        }

        if (path.EndsWith("/git/refs", StringComparison.Ordinal))
        {
            return HttpResponseFactory.Json("{}", RefStatus);
        }

        if (request.Method == HttpMethod.Delete)
        {
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        return Graphql(request.Body ?? string.Empty);
    }

    private HttpResponseMessage Graphql(string body)
    {
        if (body.Contains("createCommitOnBranch", StringComparison.Ordinal))
        {
            var index = _commits++;
            return index == FailCommit
                ? HttpResponseFactory.Json(FailedCommitAnswer)
                : HttpResponseFactory.Json("""{"data":{"createCommitOnBranch":{"commit":{"oid":"@"}}}}""".Replace("@", RemoteOid(index), StringComparison.Ordinal));
        }

        if (body.Contains("updateRefs", StringComparison.Ordinal))
        {
            return HttpResponseFactory.Json(UpdateRefsAnswer, UpdateRefsStatus);
        }

        if (body.Contains("{repository(owner:$o,name:$n){id}}", StringComparison.Ordinal))
        {
            return HttpResponseFactory.Json(RepositoryIdAnswer);
        }

        if (body.Contains("defaultBranchRef", StringComparison.Ordinal))
        {
            return HttpResponseFactory.Json("""{"data":{"repository":{"defaultBranchRef":{"target":{"oid":"@"}}}}}""".Replace("@", DefaultBranchTip, StringComparison.Ordinal));
        }

        var state = Signed ? "VALID" : "UNSIGNED";
        var nodes = CoAuthorListed ? """[{"email":"github-app-proof@users.noreply.github.com"}]""" : "[]";
        var flag = Signed.ToString().ToLowerInvariant();
        return HttpResponseFactory.Json("""
            {"data":{"repository":{"object":{"oid":"x","signature":{"state":"STATE","isValid":FLAG,"wasSignedByGitHub":FLAG,"signer":{"login":"web-flow"}},
            "author":{"user":{"login":"app[bot]"}},"committer":{"name":"GitHub","email":"noreply@github.com"},"authors":{"nodes":NODES}}}}}
            """.Replace("STATE", state, StringComparison.Ordinal).Replace("FLAG", flag, StringComparison.Ordinal).Replace("NODES", nodes, StringComparison.Ordinal));
    }
}
