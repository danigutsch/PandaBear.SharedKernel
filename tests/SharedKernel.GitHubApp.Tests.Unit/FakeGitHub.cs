using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>A fake GitHub API that records the requests and answers the calls of the App tools.</summary>
internal sealed class FakeGitHub
{
    /// <summary>Part of the fake: what it answers or records.</summary>
    public const string BaseOid = "b000000000000000000000000000000000000000";
    /// <summary>Part of the fake: what it answers or records.</summary>
    public const string Secret = "ghs_secrettoken";

    /// <summary>Part of the fake: the id of the merge commit that it answers.</summary>
    public const string MergeOid = "e000000000000000000000000000000000000000";

    private int _commits;

    /// <summary>Part of the fake: the tip of each branch that a request created, moved or that a test set.</summary>
    public Dictionary<string, string> Heads { get; } = new(StringComparer.Ordinal);

    /// <summary>Part of the fake: what runs before each request is answered, such as a cancellation.</summary>
    public Action<CapturedHttpRequest>? OnRequest { get; set; }

    /// <summary>Part of the fake: the status of a branch deletion.</summary>
    public HttpStatusCode DeleteStatus { get; set; } = HttpStatusCode.NoContent;

    /// <summary>Part of the fake: the status of a merge.</summary>
    public HttpStatusCode MergeStatus { get; set; } = HttpStatusCode.Created;

    /// <summary>Part of the fake: whether the merge commit is reported as verified.</summary>
    public bool MergeVerified { get; set; } = true;

    /// <summary>Part of the fake: the tree of the merge commit.</summary>
    public string MergeTree { get; set; } = "f000000000000000000000000000000000000000";

    /// <summary>Part of the fake: the first parent of the merge commit when the branch moved before the merge.</summary>
    public string? MovedTip { get; set; }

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

    /// <summary>Part of the fake: the installations of the App.</summary>
    public string InstallationsAnswer { get; set; } = """[{"id":22,"app_id":11}]""";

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
        OnRequest?.Invoke(request);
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

        if (path.StartsWith("/app/installations", StringComparison.Ordinal))
        {
            return HttpResponseFactory.Json(InstallationsAnswer);
        }

        if (path.Contains("/git/ref/heads/", StringComparison.Ordinal))
        {
            var head = BranchHead ?? Heads.GetValueOrDefault(path[(path.IndexOf("/git/ref/heads/", StringComparison.Ordinal) + "/git/ref/heads/".Length)..]);
            return head is null ? new HttpResponseMessage(HttpStatusCode.NotFound) : HttpResponseFactory.Json($$$"""{"object":{"sha":"{{{head}}}"}}""");
        }

        if (path.Contains("/git/", StringComparison.Ordinal) && !path.Contains("/git/ref", StringComparison.Ordinal))
        {
            return GitDatabase(request);
        }

        if (path.EndsWith("/git/refs", StringComparison.Ordinal))
        {
            using var created = JsonDocument.Parse(request.Body!);
            if (RefStatus == HttpStatusCode.Created)
            {
                Heads[created.RootElement.GetProperty("ref").GetString()!["refs/heads/".Length..]] = created.RootElement.GetProperty("sha").GetString()!;
            }

            return HttpResponseFactory.Json("{}", RefStatus);
        }

        if (path.EndsWith("/merges", StringComparison.Ordinal))
        {
            return Merge(request.Body!);
        }

        if (request.Method == HttpMethod.Delete)
        {
            return new HttpResponseMessage(DeleteStatus);
        }

        return Graphql(request.Body ?? string.Empty);
    }

    /// <summary>Part of the fake: the commit that the Git database endpoints make.</summary>
    public const string DatabaseCommit = "d000000000000000000000000000000000000000";

    private HttpResponseMessage GitDatabase(CapturedHttpRequest request)
    {
        if (request.Method == HttpMethod.Get)
        {
            return HttpResponseFactory.Json("""{"tree":{"sha":"base-tree"}}""");
        }

        var verified = Signed ? "true" : "false";
        return request.PathAndQuery.Split('/')[^1] switch
        {
            "blobs" => HttpResponseFactory.Json("""{"sha":"stored"}""", HttpStatusCode.Created),
            "trees" => HttpResponseFactory.Json("""{"sha":"new-tree"}""", HttpStatusCode.Created),
            _ => HttpResponseFactory.Json("""{"sha":"OID","verification":{"verified":FLAG}}""".Replace("OID", DatabaseCommit, StringComparison.Ordinal).Replace("FLAG", verified, StringComparison.Ordinal), HttpStatusCode.Created),
        };
    }

    private HttpResponseMessage Merge(string body)
    {
        if (MergeStatus != HttpStatusCode.Created)
        {
            return MergeStatus == HttpStatusCode.NoContent ? new HttpResponseMessage(MergeStatus) : HttpResponseFactory.Json($$"""{"message":"Merge conflict {{Secret}}"}""", MergeStatus);
        }

        using var merge = JsonDocument.Parse(body);
        var branch = merge.RootElement.GetProperty("base").GetString()!;
        var first = MovedTip ?? BranchHead ?? Heads[branch];
        Heads[branch] = MergeOid;
        var answer = """{"sha":"OID","parents":[{"sha":"FIRST"},{"sha":"SECOND"}],"commit":{"tree":{"sha":"TREE"},"verification":{"verified":FLAG}}}"""
            .Replace("OID", MergeOid, StringComparison.Ordinal)
            .Replace("FIRST", first, StringComparison.Ordinal)
            .Replace("SECOND", merge.RootElement.GetProperty("head").GetString(), StringComparison.Ordinal)
            .Replace("TREE", MergeTree, StringComparison.Ordinal)
            .Replace("FLAG", MergeVerified ? "true" : "false", StringComparison.Ordinal);
        return HttpResponseFactory.Json(answer, HttpStatusCode.Created);
    }

    private HttpResponseMessage Graphql(string body)
    {
        if (body.Contains("createCommitOnBranch", StringComparison.Ordinal))
        {
            var index = _commits++;
            if (index != FailCommit)
            {
                using var mutation = JsonDocument.Parse(body);
                Heads[mutation.RootElement.GetProperty("variables").GetProperty("input").GetProperty("branch").GetProperty("branchName").GetString()!] = RemoteOid(index);
            }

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
