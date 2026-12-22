using System.Collections.Concurrent;
using System.Globalization;
using System.Net;

namespace SharedKernel.Repositories.GitHub;

/// <summary>The issues of a GitHub repository, through the <see href="https://docs.github.com/en/rest/issues/issues">REST issues API</see>.</summary>
/// <remarks>
/// <see cref="ListOpen"/> asks GitHub only for changes since the same store last listed the label, so polling a repository without changes
/// does not use up the rate limit of the account. Keep one store for each repository that is polled.
/// </remarks>
/// <param name="repository">The repository, as <c>owner/name</c>.</param>
/// <param name="connection">The GitHub connection, which the caller disposes.</param>
/// <exception cref="ArgumentNullException">Thrown when <paramref name="repository"/> or <paramref name="connection"/> is <see langword="null"/>.</exception>
/// <exception cref="InvalidOperationException"><paramref name="repository"/> does not name a GitHub repository as <c>owner/name</c>.</exception>
public sealed class GitHubIssueStore(string repository, GitHubConnection connection) : IRepositoryIssueStore
{
    private const string Operation = "GitHub issues";
    private static readonly ForgeItems Items = new(Operation);
    private readonly ConcurrentDictionary<Uri, (string EntityTag, List<RepositoryIssue?> Issues)> _pages = new();
    private readonly GitHubRepositoryApi _api = new(repository, connection, Operation, ForgeItems.MaxResponseBytes, TimeProvider.System);

    /// <inheritdoc />
    public string Repository => _api.Repository;

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="label"/> is blank, <c>.</c> or <c>..</c>, or has a comma.</exception>
    /// <exception cref="InvalidOperationException">GitHub refuses a request or returns an invalid answer, or more than 5,000 issues have the label.</exception>
    public async Task<IReadOnlyList<RepositoryIssue>> ListOpen(string label, CancellationToken cancellationToken)
    {
        ForgeItems.CheckLabel(label);
        List<RepositoryIssue> issues = [];
        for (var page = 1; page <= ForgeItems.MaxPages; page++)
        {
            var entries = await ReadPage(PageRequest(label, page), cancellationToken).ConfigureAwait(false);
            issues.AddRange(entries.OfType<RepositoryIssue>().Where(issue => issue.IsOpen && issue.HasLabel(label)));
            if (entries.Count < ForgeItems.PageSize)
            {
                Forget(label, page + 1);
                return issues;
            }
        }

        throw new InvalidOperationException($"{Operation} of {Repository} with the label {label} span more than {ForgeItems.MaxPages} pages.");
    }

    /// <inheritdoc />
    public async Task<RepositoryIssue?> Find(long number, CancellationToken cancellationToken)
    {
        var request = _api.Request(HttpMethod.Get, Path(number), HttpStatusCode.OK) with { Handled = HttpStatusCode.NotFound };
        var answer = await _api.Send(request, cancellationToken).ConfigureAwait(false);
        return answer.Status == HttpStatusCode.NotFound ? null : Items.Issue(answer.Content);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="body"/> is blank.</exception>
    public async Task Comment(long number, string body, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(body);
        var request = _api.Request(HttpMethod.Post, Path(number) + "/comments", HttpStatusCode.Created) with { Body = ForgeItems.Json(writer => writer.WriteString("body", body)) };
        await _api.Send(request, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <remarks>GitHub creates a label that the repository does not have.</remarks>
    /// <exception cref="ArgumentException"><paramref name="label"/> is blank, <c>.</c> or <c>..</c>, or has a comma.</exception>
    public async Task AddLabel(long number, string label, CancellationToken cancellationToken)
    {
        ForgeItems.CheckLabel(label);
        await _api.Send(_api.Request(HttpMethod.Post, Path(number) + "/labels", HttpStatusCode.OK) with { Body = ForgeItems.LabelBody(label) }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="label"/> is blank, <c>.</c> or <c>..</c>, or has a comma.</exception>
    /// <exception cref="InvalidOperationException">GitHub refuses the request, or the issue does not exist.</exception>
    public async Task RemoveLabel(long number, string label, CancellationToken cancellationToken)
    {
        ForgeItems.CheckLabel(label);
        var request = _api.Request(HttpMethod.Delete, $"{Path(number)}/labels/{Uri.EscapeDataString(label)}", HttpStatusCode.OK) with { Handled = HttpStatusCode.NotFound };
        var answer = await _api.Send(request, cancellationToken).ConfigureAwait(false);

        if (answer.Status != HttpStatusCode.NotFound)
        {
            return;
        }

        // WHY: GitHub answers 404 for an issue without the label, and also for an issue that is missing or that the account cannot see.
        var issue = await Find(number, cancellationToken).ConfigureAwait(false);
        if (issue is null || issue.HasLabel(label))
        {
            throw new InvalidOperationException($"{Operation} failed with HTTP 404.");
        }
    }

    private static string Path(long number) => string.Create(CultureInfo.InvariantCulture, $"issues/{number}");

    private ForgeRequest PageRequest(string label, int page) => _api.Request(
        HttpMethod.Get,
        string.Create(
            CultureInfo.InvariantCulture,
            $"issues?state=open&labels={Uri.EscapeDataString(label)}&sort=created&direction=asc&per_page={ForgeItems.PageSize}&page={page}"),
        HttpStatusCode.OK);

    /// <summary>Drops the pages from <paramref name="page"/> on, which a shorter list no longer has.</summary>
    private void Forget(string label, int page)
    {
        while (_pages.TryRemove(PageRequest(label, page).Address, out _))
        {
            page++;
        }
    }

    private async Task<List<RepositoryIssue?>> ReadPage(ForgeRequest request, CancellationToken cancellationToken)
    {
        if (_pages.TryGetValue(request.Address, out var known))
        {
            request = request with { EntityTag = known.EntityTag, Handled = HttpStatusCode.NotModified };
        }

        var answer = await _api.Send(request, cancellationToken).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.NotModified)
        {
            return known.Issues;
        }

        var issues = Items.Issues(answer.Content);
        if (answer.Headers.ETag is { } entityTag)
        {
            _pages[request.Address] = (entityTag.ToString(), issues);
        }
        else
        {
            _pages.TryRemove(request.Address, out _);
        }

        return issues;
    }
}
