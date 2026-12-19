using System.Globalization;
using System.Net;
using SharedKernel.Forgejo;

namespace SharedKernel.Repositories.Forgejo;

/// <summary>The pull requests of a Forgejo repository, through <see href="https://code.forgejo.org/api/swagger">the Forgejo REST API</see>.</summary>
public sealed class ForgejoPullRequestStore : IRepositoryPullRequestStore
{
    /// <summary>The start of a title that makes a pull request a draft, unless the instance has other prefixes.</summary>
    private const string DraftPrefix = "WIP: ";

    private const string Operation = "Forgejo pull requests";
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
}
