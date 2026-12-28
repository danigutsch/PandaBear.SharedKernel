using System.Globalization;
using System.Net;
using System.Text.Json;
using SharedKernel.Forgejo;

namespace SharedKernel.Repositories.Forgejo;

/// <summary>The pull requests of a Forgejo repository, through <see href="https://code.forgejo.org/api/swagger">the Forgejo REST API</see>.</summary>
public sealed class ForgejoPullRequestStore : IRepositoryPullRequestStore
{
    /// <summary>The start of a title that makes a pull request a draft, unless the instance has other prefixes.</summary>
    private const string DraftPrefix = "WIP: ";

    private const string Operation = "Forgejo pull requests";
    private const string HeadOutOfDate = "head out of date";
    private static readonly string[] ReadyPrefixes = ["WIP:", "[WIP]"];
    private static readonly ForgeItems Items = new(Operation);
    private readonly ForgejoConnection _connection;
    private readonly Func<ForgeRequest, CancellationToken, Task<ForgeAnswer>> _send;

    /// <summary>Creates the store of the repository of <paramref name="connection"/>.</summary>
    /// <param name="connection">The connection, which the caller disposes.</param>
    /// <exception cref="ArgumentNullException"><paramref name="connection"/> is <see langword="null"/>.</exception>
    public ForgejoPullRequestStore(ForgejoConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);
        _connection = connection;
        _send = connection.Sender(Operation, ForgeItems.MaxResponseBytes);
    }

    /// <inheritdoc />
    public string Repository => _connection.Repository;

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="head"/> is blank.</exception>
    /// <exception cref="InvalidOperationException">Forgejo refuses a request or returns an invalid answer, or there are more than 100 pages.</exception>
    public async Task<RepositoryPullRequest?> FindOpen(string head, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(head);
        try
        {
            var found = await ForgejoPager.ReadAll(ReadPage, ForgeItems.MaxPages, $"The pull requests of {Repository} for {head}", cancellationToken).ConfigureAwait(false);
            return found
                .Where(item => item.PullRequest.Head == head && string.Equals(item.HeadRepository, Repository, StringComparison.OrdinalIgnoreCase))
                .Select(static item => item.PullRequest)
                .FirstOrDefault();
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }

        async Task<ForgejoPage<(RepositoryPullRequest PullRequest, string? HeadRepository)>> ReadPage(int page, CancellationToken ct)
        {
            var path = string.Create(
                CultureInfo.InvariantCulture,
                $"pulls?state=open&head={Uri.EscapeDataString(head)}&sort=oldest&limit={ForgejoPager.PageSize}&page={page}");
            var answer = await _send(_connection.Request(HttpMethod.Get, path, HttpStatusCode.OK), ct).ConfigureAwait(false);
            return ForgejoPager.Page(Items.PullRequests(answer.Content), answer.Headers);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// Forgejo marks a draft by the start of its title, so the title gets <c>WIP: </c>. An administrator can configure other prefixes; a
    /// pull request that is then not a draft is closed again.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="draft"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">Forgejo refuses the request or returns an invalid answer, or the instance does not use <c>WIP:</c> for drafts.</exception>
    public async Task<RepositoryPullRequest> CreateDraft(RepositoryPullRequestDraft draft, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var body = ForgeItems.Json(writer =>
        {
            writer.WriteString("title", DraftPrefix + draft.Title);
            writer.WriteString("body", draft.Body);
            writer.WriteString("head", draft.Head);
            writer.WriteString("base", draft.Base);
        });
        return await new ForgeDrafts(Operation, Repository, _send).Open(
            _connection.Request(HttpMethod.Post, "pulls", HttpStatusCode.Created) with { Body = body },
            number => _connection.Request(HttpMethod.Patch, string.Create(CultureInfo.InvariantCulture, $"pulls/{number}"), HttpStatusCode.Created),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>Forgejo marks a draft by the start of its title, so the store takes <c>WIP:</c> or <c>[WIP]</c> away. An instance with other prefixes is reported.</remarks>
    /// <exception cref="InvalidOperationException">Forgejo refuses a request or returns an invalid answer, or the pull request is still a draft afterwards.</exception>
    public async Task MarkReady(long number, CancellationToken cancellationToken)
    {
        var found = await _send(_connection.Request(HttpMethod.Get, PullPath(number), HttpStatusCode.OK), cancellationToken).ConfigureAwait(false);
        var (title, isDraft) = Read(found.Content, static root => (root.GetProperty("title").GetString() ?? "", IsDraft(root)));
        if (!isDraft)
        {
            return;
        }

        var ready = title.TrimStart();
        foreach (var prefix in ReadyPrefixes)
        {
            if (ready.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                ready = ready[prefix.Length..].TrimStart();
                break;
            }
        }

        var request = _connection.Request(HttpMethod.Patch, PullPath(number), HttpStatusCode.Created) with { Body = ForgeItems.Json(writer => writer.WriteString("title", ready)) };
        var answer = await _send(request, cancellationToken).ConfigureAwait(false);
        if (Read(answer.Content, IsDraft))
        {
            throw new InvalidOperationException($"{Operation}: pull request {number} of {Repository} is still a draft. The instance probably marks drafts in another way than WIP: or [WIP].");
        }
    }

    /// <inheritdoc />
    /// <remarks>Forgejo Actions and other tools report as commit statuses. A commit without statuses has the state "pending" there, so the count decides.</remarks>
    /// <exception cref="ArgumentException"><paramref name="commit"/> is not a full hash.</exception>
    /// <exception cref="InvalidOperationException">Forgejo refuses the request or returns an invalid answer.</exception>
    public async Task<CommitChecks> ReadChecks(string commit, CancellationToken cancellationToken)
    {
        ForgeMerges.CheckCommit(commit, nameof(commit));
        var answer = await _send(_connection.Request(HttpMethod.Get, $"commits/{commit}/status", HttpStatusCode.OK), cancellationToken).ConfigureAwait(false);
        return Read(answer.Content, static root =>
        {
            var checks = new List<(string Name, bool? Passed)>();
            var pending = new List<string>();
            if (root.TryGetProperty("statuses", out var statuses) && statuses.ValueKind is JsonValueKind.Array)
            {
                foreach (var status in statuses.EnumerateArray())
                {
                    Add(status.GetProperty("context").GetString() ?? "", status.GetProperty("status").GetString(), checks, pending);
                }
            }

            var listed = ForgeMerges.Combine(checks, pending);
            var total = root.GetProperty("total_count").GetInt32();
            if (total == 0)
            {
                return new CommitChecks(CommitCheckState.None, 0, []);
            }

            // WHY: The list can be one page of many, so the state that Forgejo computed over all of them decides, and the list only gives names.
            var all = new List<(string Name, bool? Passed)>();
            var waiting = new List<string>();
            Add("", root.GetProperty("state").GetString(), all, waiting);
            return ForgeMerges.Combine(all, waiting) with { Total = total, NotPassed = listed.NotPassed };
        });
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="head"/> is not a full hash.</exception>
    /// <exception cref="InvalidOperationException">Forgejo refuses the request in another way than not merging, or returns an invalid answer.</exception>
    public async Task<PullRequestMerge> Merge(long number, string head, PullRequestMergeMethod method, CancellationToken cancellationToken)
    {
        ForgeMerges.CheckCommit(head, nameof(head));
        var body = ForgeItems.Json(writer =>
        {
            writer.WriteString("Do", method is PullRequestMergeMethod.Squash ? "squash" : "merge");

            // WHY: Forgejo skips the comparison for an empty value, so the hash is always sent.
            writer.WriteString("head_commit_id", head);
        });
        var request = _connection.Request(HttpMethod.Post, PullPath(number) + "/merge", HttpStatusCode.OK) with { Body = body, Hidden = [HttpStatusCode.MethodNotAllowed, HttpStatusCode.Conflict] };
        var answer = await _send(request, cancellationToken).ConfigureAwait(false);
        if (answer.Status is HttpStatusCode.OK)
        {
            return new PullRequestMerge(PullRequestMergeOutcome.Merged, null);
        }

        var reason = ForgeMerges.Reason(answer.Content);
        var moved = answer.Status is HttpStatusCode.Conflict && reason.Contains(HeadOutOfDate, StringComparison.OrdinalIgnoreCase);
        return new PullRequestMerge(moved ? PullRequestMergeOutcome.HeadMoved : PullRequestMergeOutcome.Refused, reason);
    }

    private static string PullPath(long number) => string.Create(CultureInfo.InvariantCulture, $"pulls/{number}");

    private static bool IsDraft(JsonElement root) => root.TryGetProperty("draft", out var draft) && draft.ValueKind is JsonValueKind.True;

    private static void Add(string name, string? state, List<(string Name, bool? Passed)> checks, List<string> pending)
    {
        switch (state)
        {
            case "success":
                checks.Add((name, true));
                break;
            case "skipped":
                checks.Add((name, null));
                break;
            case "pending":
                pending.Add(name);
                break;
            default:
                checks.Add((name, false));
                break;
        }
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
