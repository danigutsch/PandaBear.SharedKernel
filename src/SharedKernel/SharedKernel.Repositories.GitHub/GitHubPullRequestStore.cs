using System.Globalization;
using System.Net;
using System.Text.Json;

namespace SharedKernel.Repositories.GitHub;

/// <summary>The pull requests of a GitHub repository, through the <see href="https://docs.github.com/en/rest/pulls/pulls">REST pulls API</see>.</summary>
/// <param name="repository">The repository, as <c>owner/name</c>.</param>
/// <param name="connection">The GitHub connection, which the caller disposes.</param>
/// <exception cref="ArgumentNullException">Thrown when <paramref name="repository"/> or <paramref name="connection"/> is <see langword="null"/>.</exception>
/// <exception cref="InvalidOperationException"><paramref name="repository"/> does not name a GitHub repository as <c>owner/name</c>.</exception>
public sealed class GitHubPullRequestStore(string repository, GitHubConnection connection) : IRepositoryPullRequestStore
{
    private const string Operation = "GitHub pull requests";
    private const int ChecksPerPage = 100;
    private const int MaxCheckPages = 10;
    private const string ReadyMutation = "mutation($id: ID!) { markPullRequestReadyForReview(input: { pullRequestId: $id }) { pullRequest { isDraft } } }";
    private static readonly Uri GraphQl = new("https://api.github.com/graphql");
    private static readonly ForgeItems Items = new(Operation);
    private readonly GitHubRepositoryApi _api = new(repository, connection, Operation, ForgeItems.MaxResponseBytes, TimeProvider.System);

    /// <inheritdoc />
    public string Repository => _api.Repository;

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="head"/> is blank.</exception>
    public async Task<RepositoryPullRequest?> FindOpen(string head, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(head);

        // WHY: The filter names the owner and the branch, so one page holds every match: a fork has another owner.
        var path = string.Create(
            CultureInfo.InvariantCulture,
            $"pulls?state=open&head={Uri.EscapeDataString(_api.Owner + ":" + head)}&sort=created&direction=asc&per_page={ForgeItems.PageSize}&page=1");
        var answer = await _api.Send(_api.Request(HttpMethod.Get, path, HttpStatusCode.OK), cancellationToken).ConfigureAwait(false);
        return Items.PullRequests(answer.Content)
            .Where(item => item.PullRequest.Head == head && string.Equals(item.HeadRepository, Repository, StringComparison.OrdinalIgnoreCase))
            .Select(static item => item.PullRequest)
            .FirstOrDefault();
    }

    /// <inheritdoc />
    /// <remarks>GitHub offers drafts in private repositories only on paid plans, and otherwise refuses the request.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="draft"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">GitHub refuses the request or returns an invalid answer, or the pull request is not a draft.</exception>
    public async Task<RepositoryPullRequest> CreateDraft(RepositoryPullRequestDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var body = ForgeItems.Json(writer =>
        {
            writer.WriteString("title", draft.Title);
            writer.WriteString("body", draft.Body);
            writer.WriteString("head", draft.Head);
            writer.WriteString("base", draft.Base);
            writer.WriteBoolean("draft", true);
        });
        return await new ForgeDrafts(Operation, Repository, _api.Send).Open(
            _api.Request(HttpMethod.Post, "pulls", HttpStatusCode.Created) with { Body = body },
            number => _api.Request(HttpMethod.Patch, string.Create(CultureInfo.InvariantCulture, $"pulls/{number}"), HttpStatusCode.OK),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>GitHub has no REST call for this, so the store uses the GraphQL mutation <c>markPullRequestReadyForReview</c>.</remarks>
    /// <exception cref="InvalidOperationException">GitHub refuses a request or returns an invalid answer, or the pull request is still a draft afterwards.</exception>
    public async Task MarkReady(long number, CancellationToken cancellationToken)
    {
        var found = await _api.Send(_api.Request(HttpMethod.Get, PullPath(number), HttpStatusCode.OK), cancellationToken).ConfigureAwait(false);
        var (id, isDraft) = Read(found.Content, static root => (root.GetProperty("node_id").GetString(), root.TryGetProperty("draft", out var draft) && draft.ValueKind is JsonValueKind.True));
        if (!isDraft)
        {
            return;
        }

        var body = ForgeItems.Json(writer =>
        {
            writer.WriteString("query", ReadyMutation);
            writer.WriteStartObject("variables");
            writer.WriteString("id", id);
            writer.WriteEndObject();
        });
        var answer = await _api.Send(new ForgeRequest(HttpMethod.Post, GraphQl, HttpStatusCode.OK) { Body = body }, cancellationToken).ConfigureAwait(false);
        var stillDraft = Read(answer.Content, static root =>
            root.TryGetProperty("errors", out var errors) && errors.ValueKind is JsonValueKind.Array && errors.GetArrayLength() > 0
            || !root.TryGetProperty("data", out var data)
            || data.ValueKind is not JsonValueKind.Object
            || !data.TryGetProperty("markPullRequestReadyForReview", out var result)
            || result.ValueKind is not JsonValueKind.Object
            || result.GetProperty("pullRequest").GetProperty("isDraft").ValueKind is not JsonValueKind.False);
        if (stillDraft)
        {
            throw new InvalidOperationException($"{Operation}: GitHub did not make pull request {number} of {Repository} ready for review. The token may lack the permission to change pull requests.");
        }
    }

    /// <inheritdoc />
    /// <remarks>GitHub has check runs and commit statuses, and both count. A skipped or neutral check run says nothing.</remarks>
    /// <exception cref="ArgumentException"><paramref name="commit"/> is not a full hash.</exception>
    /// <exception cref="InvalidOperationException">GitHub refuses a request or returns an invalid answer, or there are more check runs than the store reads.</exception>
    public async Task<CommitChecks> ReadChecks(string commit, CancellationToken cancellationToken)
    {
        ForgeMerges.CheckCommit(commit, nameof(commit));
        var checks = new List<(string Name, bool? Passed)>();
        var pending = new List<string>();
        for (var page = 1; ; page++)
        {
            if (page > MaxCheckPages)
            {
                throw new InvalidOperationException($"{Operation}: commit {commit} of {Repository} has more than {MaxCheckPages * ChecksPerPage} check runs.");
            }

            var path = string.Create(CultureInfo.InvariantCulture, $"commits/{commit}/check-runs?filter=latest&per_page={ChecksPerPage}&page={page}");
            var answer = await _api.Send(_api.Request(HttpMethod.Get, path, HttpStatusCode.OK), cancellationToken).ConfigureAwait(false);
            var (total, read) = Read(answer.Content, root =>
            {
                var runs = root.GetProperty("check_runs");
                foreach (var run in runs.EnumerateArray())
                {
                    AddRun(run, checks, pending);
                }

                return (root.GetProperty("total_count").GetInt32(), runs.GetArrayLength());
            });
            if (read == 0 || checks.Count + pending.Count >= total)
            {
                break;
            }
        }

        var statusPath = string.Create(CultureInfo.InvariantCulture, $"commits/{commit}/status?per_page={ChecksPerPage}");
        var combined = await _api.Send(_api.Request(HttpMethod.Get, statusPath, HttpStatusCode.OK), cancellationToken).ConfigureAwait(false);
        Read(combined.Content, root =>
        {
            foreach (var status in root.GetProperty("statuses").EnumerateArray())
            {
                var name = status.GetProperty("context").GetString() ?? "";
                switch (status.GetProperty("state").GetString())
                {
                    case "success":
                        checks.Add((name, true));
                        break;
                    case "pending":
                        pending.Add(name);
                        break;
                    default:
                        checks.Add((name, false));
                        break;
                }
            }

            return 0;
        });
        return ForgeMerges.Combine(checks, pending);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="head"/> is not a full hash.</exception>
    /// <exception cref="InvalidOperationException">GitHub refuses the request in another way than not merging, or returns an invalid answer.</exception>
    public async Task<PullRequestMerge> Merge(long number, string head, PullRequestMergeMethod method, CancellationToken cancellationToken)
    {
        ForgeMerges.CheckCommit(head, nameof(head));
        var body = ForgeItems.Json(writer =>
        {
            writer.WriteString("sha", head);
            writer.WriteString("merge_method", method is PullRequestMergeMethod.Squash ? "squash" : "merge");
        });
        var request = _api.Request(HttpMethod.Put, PullPath(number) + "/merge", HttpStatusCode.OK) with { Body = body, Hidden = [HttpStatusCode.MethodNotAllowed, HttpStatusCode.Conflict] };
        var answer = await _api.Send(request, cancellationToken).ConfigureAwait(false);
        return answer.Status switch
        {
            HttpStatusCode.Conflict => new PullRequestMerge(PullRequestMergeOutcome.HeadMoved, ForgeMerges.Reason(answer.Content)),
            HttpStatusCode.MethodNotAllowed => new PullRequestMerge(PullRequestMergeOutcome.Refused, ForgeMerges.Reason(answer.Content)),
            _ when Read(answer.Content, static root => root.TryGetProperty("merged", out var merged) && merged.ValueKind is JsonValueKind.True) => new PullRequestMerge(PullRequestMergeOutcome.Merged, null),
            _ => new PullRequestMerge(PullRequestMergeOutcome.Refused, ForgeMerges.Reason(answer.Content)),
        };
    }

    private static string PullPath(long number) => string.Create(CultureInfo.InvariantCulture, $"pulls/{number}");

    private static void AddRun(JsonElement run, List<(string Name, bool? Passed)> checks, List<string> pending)
    {
        var name = run.GetProperty("name").GetString() ?? "";
        if (run.GetProperty("status").GetString() != "completed")
        {
            pending.Add(name);
            return;
        }

        checks.Add((name, run.GetProperty("conclusion").GetString() switch
        {
            "success" => true,
            "neutral" or "skipped" => null,
            _ => false,
        }));
    }

    private static T Read<T>(byte[] content, Func<JsonElement, T> read)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            return read(document.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            throw new InvalidOperationException($"{Operation} returned an invalid answer.", exception);
        }
    }
}
