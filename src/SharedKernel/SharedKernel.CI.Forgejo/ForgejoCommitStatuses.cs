using System.Globalization;
using System.Net.Http.Headers;
using SharedKernel.Forge;
using SharedKernel.Forgejo;

namespace SharedKernel.CI.Forgejo;

/// <summary>
/// Reads the latest status of each context of a commit through <c>GET /repos/{owner}/{repo}/commits/{ref}/status</c> of the
/// <see href="https://forgejo.org/docs/latest/user/api-usage/">Forgejo API</see>. The <c>statuses</c> endpoint beside it lists
/// every report instead, so a success that a later run replaced is still in it. Each request has a one-minute timeout, and
/// nothing is retried.
/// </summary>
public sealed class ForgejoCommitStatuses : IDisposable
{
    private const int MaxPages = 200;

    private readonly HttpClient _client;
    private readonly string _commitsPath;

    /// <summary>Creates the reader of the commit statuses of <paramref name="repository"/> on <paramref name="server"/>.</summary>
    /// <param name="handler">Sends the requests; the reader disposes it. It should refuse redirects, so the token never reaches another address.</param>
    /// <param name="server">The HTTPS address of the Forgejo instance, such as <c>https://codeberg.org</c>.</param>
    /// <param name="repository">The repository as <c>owner/name</c>.</param>
    /// <param name="userAgent">Names the caller, such as <c>sharedkernel-ci/1.0</c>.</param>
    /// <param name="token">The token from <see cref="ForgejoToken.Find"/>, or <see langword="null"/> to read a public repository anonymously.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handler"/>, <paramref name="server"/>, <paramref name="repository"/>, or <paramref name="userAgent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="server"/> is not an HTTPS address, <paramref name="repository"/> is not <c>owner/name</c>, or <paramref name="token"/> is empty.</exception>
    public ForgejoCommitStatuses(HttpMessageHandler handler, Uri server, string repository, ProductInfoHeaderValue userAgent, string? token)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(userAgent);
        var (owner, name) = RepositoryName.Parse(repository, nameof(repository));

        _commitsPath = "repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name) + "/commits/";
        _client = ForgejoApiClient.Create(handler, server, userAgent, token);
        _client.Timeout = Timeout.InfiniteTimeSpan;
    }

    /// <summary>Reads every page of the latest statuses of <paramref name="commit"/>.</summary>
    /// <param name="commit">The full object ID of the commit.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <returns>The latest status of each context; empty for a commit without statuses.</returns>
    /// <exception cref="ArgumentException"><paramref name="commit"/> is <see langword="null"/>, empty, or white-space.</exception>
    /// <exception cref="HttpRequestException">The server could not be reached or answered with another status than 200 OK.</exception>
    /// <exception cref="InvalidDataException">A page is not a valid combined status, or there are more than 200 pages.</exception>
    /// <exception cref="TimeoutException">A request took longer than a minute.</exception>
    public async Task<IReadOnlyList<CommitStatus>> Read(string commit, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(commit);
        return await ForgejoPager.ReadAll(
            async (page, token) => await ReadPage(commit, page, token).ConfigureAwait(false), MaxPages, "The statuses of commit " + commit, ct).ConfigureAwait(false);
    }

    /// <summary>Disposes the client and its handler.</summary>
    public void Dispose() => _client.Dispose();

    private async Task<ForgejoPage<CommitStatus>> ReadPage(string commit, int page, CancellationToken ct)
    {
        var uri = new Uri(
            _client.BaseAddress!,
            string.Create(CultureInfo.InvariantCulture, $"{_commitsPath}{Uri.EscapeDataString(commit)}/status?limit={ForgejoPager.PageSize}&page={page}"));
        return await ForgejoResponses.Get(
            _client,
            uri,
            ForgejoJsonContext.Default.ForgejoCombinedStatus,
            "a combined status",
            (combined, response) => ForgejoPager.Page(
                (CommitStatus[])[.. (combined.Statuses ?? []).Select(status => status is null
                    ? throw new InvalidDataException($"GET {uri} returned a combined status that is not valid: a status is null.")
                    : new CommitStatus(status.Context, status.Status))],
                response.Headers),
            ct).ConfigureAwait(false);
    }
}
