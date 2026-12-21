using System.Globalization;
using System.Net;

namespace SharedKernel.Repositories.GitHub;

/// <summary>The pull requests of a GitHub repository, through the <see href="https://docs.github.com/en/rest/pulls/pulls">REST pulls API</see>.</summary>
/// <param name="repository">The repository, as <c>owner/name</c>.</param>
/// <param name="connection">The GitHub connection, which the caller disposes.</param>
/// <exception cref="ArgumentNullException">Thrown when <paramref name="repository"/> or <paramref name="connection"/> is <see langword="null"/>.</exception>
/// <exception cref="InvalidOperationException"><paramref name="repository"/> does not name a GitHub repository as <c>owner/name</c>.</exception>
public sealed class GitHubPullRequestStore(string repository, GitHubConnection connection) : IRepositoryPullRequestStore
{
    private const string Operation = "GitHub pull requests";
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
}
