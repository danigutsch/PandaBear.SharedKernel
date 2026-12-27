using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using SharedKernel.Forge;
using SharedKernel.Forgejo;

namespace SharedKernel.Repositories.Forgejo;

/// <summary>
/// Reads a pull request of a Forgejo repository and the issues that its text names, through
/// <see href="https://code.forgejo.org/api/swagger">the Forgejo REST API</see>: <c>GET /repos/{owner}/{repo}/pulls/{index}</c> and
/// <c>GET /repos/{owner}/{repo}/issues/{index}</c>, which also answers for the number of a pull request.
/// </summary>
/// <remarks>
/// The token is sent only with requests for <see cref="Repository"/>. Each request times out after 30 seconds and reads at most
/// 512 KiB.
/// </remarks>
public sealed class ForgejoPullRequestIssueSource : IPullRequestIssueSource, IDisposable
{
    private const string Operation = "Forgejo closing issue check";
    private const int MaxResponseBytes = 512 * 1024;
    private static readonly ForgeItems Items = new(Operation);
    private static readonly HttpStatusCode[] Hidden = [HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden, HttpStatusCode.NotFound, HttpStatusCode.Gone];
    private readonly HttpClient _client;
    private readonly ForgeHttp _anonymous;
    private readonly ForgeHttp _authorized;

    /// <summary>Creates the source for the pull requests of <paramref name="repository"/> on <paramref name="server"/>.</summary>
    /// <param name="handler">Sends the requests; the source disposes it. It should refuse redirects, so the token never reaches another address.</param>
    /// <param name="server">The HTTPS address of the Forgejo instance, such as <c>https://codeberg.org</c>.</param>
    /// <param name="repository">The repository, as <c>owner/name</c>.</param>
    /// <param name="userAgent">Names the caller, such as <c>my-tool/1.0</c>.</param>
    /// <param name="token">The token from <see cref="ForgejoToken.Find"/>, or <see langword="null"/> to read a public repository anonymously.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handler"/>, <paramref name="server"/>, <paramref name="repository"/>, or <paramref name="userAgent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="repository"/> is not <c>owner/name</c>, <paramref name="server"/> is not an absolute HTTPS address without user information, a query, or a fragment, or <paramref name="token"/> is empty or white-space.</exception>
    public ForgejoPullRequestIssueSource(HttpMessageHandler handler, Uri server, string repository, ProductInfoHeaderValue userAgent, string? token)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(userAgent);
        RepositoryName.Parse(repository, nameof(repository));
        if (token is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(token);
        }

        Repository = repository;

        // WHY: the client holds no token, so a request for another repository cannot carry it by default.
        _client = ForgejoApiClient.Create(handler, server, userAgent, token: null);
        _client.Timeout = Timeout.InfiniteTimeSpan;
        _anonymous = new ForgeHttp(Operation, MaxResponseBytes, TimeProvider.System);
        _authorized = token is null
            ? _anonymous
            : new ForgeHttp(Operation, MaxResponseBytes, TimeProvider.System, headers => headers.Authorization = new AuthenticationHeaderValue("token", token));
    }

    /// <inheritdoc />
    public string Repository { get; }

    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is less than 1.</exception>
    /// <exception cref="InvalidOperationException">Forgejo refuses the request, or returns an invalid answer or another pull request.</exception>
    /// <exception cref="TimeoutException">Forgejo does not answer within 30 seconds.</exception>
    public async Task<PullRequestDescription> ReadPullRequest(long number, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        var request = Request(Repository, "pulls", number) with { FailureDetail = " for the pull request." };
        var answer = await _authorized.Send(_client, request, cancellationToken).ConfigureAwait(false);
        var pullRequest = Items.Description(answer.Content);
        return pullRequest.Number == number ? pullRequest : throw InvalidResponse();
    }

    /// <inheritdoc />
    /// <remarks>Forgejo answers 404 for a missing issue and for a repository that the account cannot see; 401, 403 and 410 count the same.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="repository"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="repository"/> is not <c>owner/name</c>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is less than 1.</exception>
    /// <exception cref="InvalidOperationException">Forgejo answers with another status, or returns an invalid answer or another issue.</exception>
    /// <exception cref="TimeoutException">Forgejo does not answer within 30 seconds.</exception>
    public async Task<ReferencedIssue?> ReadIssue(string repository, long number, CancellationToken cancellationToken)
    {
        RepositoryName.Parse(repository, nameof(repository));
        ArgumentOutOfRangeException.ThrowIfLessThan(number, 1);
        var request = Request(repository, "issues", number) with
        {
            Hidden = Hidden,
            FailureDetail = string.Create(CultureInfo.InvariantCulture, $" for {repository}#{number}."),
        };
        var sender = string.Equals(repository, Repository, StringComparison.Ordinal) ? _authorized : _anonymous;
        var answer = await sender.Send(_client, request, cancellationToken).ConfigureAwait(false);
        if (answer.Status != HttpStatusCode.OK)
        {
            return null;
        }

        var issue = Items.Reference(answer.Content);
        return issue.Number == number ? issue : throw InvalidResponse();
    }

    /// <summary>Disposes the client and its handler.</summary>
    public void Dispose() => _client.Dispose();

    private static InvalidOperationException InvalidResponse() => new($"{Operation} returned an invalid response.");

    private ForgeRequest Request(string repository, string resource, long number)
    {
        var (owner, name) = RepositoryName.Parse(repository, nameof(repository));
        var path = string.Create(CultureInfo.InvariantCulture, $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/{resource}/{number}");
        return new ForgeRequest(HttpMethod.Get, new Uri(_client.BaseAddress!, path), HttpStatusCode.OK);
    }
}
