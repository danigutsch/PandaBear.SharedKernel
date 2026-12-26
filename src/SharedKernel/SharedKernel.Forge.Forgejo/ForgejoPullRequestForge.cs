using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SharedKernel.Forgejo;
using SharedKernel.Repositories;

namespace SharedKernel.Forge.Forgejo;

/// <summary>
/// The pull requests, branches and checks of a Forgejo repository, through
/// <see href="https://code.forgejo.org/api/swagger">the Forgejo REST API</see>. Each request has a 30 second limit, nothing is
/// retried, and no message repeats what Forgejo answered.
/// </summary>
public sealed class ForgejoPullRequestForge : IPullRequestForge, IDisposable
{
    private const string Operation = "Forgejo merge train";
    private const int MaxResponseBytes = 16 * 1024 * 1024;
    private const int MaxPages = 200;

    private readonly HttpClient _client;
    private readonly ForgeHttp _http;
    private readonly string _path;

    /// <summary>Creates the forge of <paramref name="repository"/> on <paramref name="server"/>.</summary>
    /// <param name="handler">Sends the requests; the forge disposes it. It should refuse redirects, so the token never reaches another address.</param>
    /// <param name="server">The HTTPS address of the Forgejo instance, such as <c>https://codeberg.org</c>.</param>
    /// <param name="repository">The repository, as <c>owner/name</c>.</param>
    /// <param name="userAgent">Names the caller, such as <c>my-tool/1.0</c>.</param>
    /// <param name="token">The access token, which merging requires, or <see langword="null"/> to read a public repository anonymously.</param>
    /// <exception cref="ArgumentNullException"><paramref name="handler"/>, <paramref name="server"/>, <paramref name="repository"/>, or <paramref name="userAgent"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="repository"/> is not <c>owner/name</c>, <paramref name="server"/> is not an absolute HTTPS address without user information, a query, or a fragment, or <paramref name="token"/> is empty or white-space.</exception>
    public ForgejoPullRequestForge(HttpMessageHandler handler, Uri server, string repository, ProductInfoHeaderValue userAgent, string? token)
        : this(handler, server, repository, userAgent, token, TimeProvider.System)
    {
    }

    /// <summary>Creates the forge with an explicit time source for the request limit.</summary>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="token"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="repository"/>, <paramref name="server"/>, or <paramref name="token"/> is not valid.</exception>
    internal ForgejoPullRequestForge(HttpMessageHandler handler, Uri server, string repository, ProductInfoHeaderValue userAgent, string? token, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(server);
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(userAgent);
        ArgumentNullException.ThrowIfNull(timeProvider);
        var (owner, name) = ForgejoRepositoryName.Parse(repository, nameof(repository));

        Repository = repository;
        _path = $"repos/{Uri.EscapeDataString(owner)}/{Uri.EscapeDataString(name)}/";
        _http = new ForgeHttp(Operation, MaxResponseBytes, timeProvider, refused: static (message, status) => new ForgeException(message, (int)status));
        _client = ForgejoApiClient.Create(handler, server, userAgent, token);
        _client.Timeout = Timeout.InfiniteTimeSpan;
    }

    /// <inheritdoc />
    public string Repository { get; }

    /// <summary>Disposes the client and its handler.</summary>
    public void Dispose() => _client.Dispose();

    /// <inheritdoc />
    public async Task<IReadOnlyList<OpenPullRequest>> ListOpen(CancellationToken cancellationToken) =>
        await ReadAll(
            page => string.Create(CultureInfo.InvariantCulture, $"pulls?state=open&sort=oldest&limit={ForgejoPager.PageSize}&page={page}"),
            static (root, answer) => ForgejoPager.Page(ForgejoAnswers.PullRequests(root), answer.Headers),
            "The open pull requests",
            cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<PullRequestOutcome> Read(long number, CancellationToken cancellationToken) =>
        Parse(await Send(HttpMethod.Get, PullPath(number), HttpStatusCode.OK, null, cancellationToken).ConfigureAwait(false), ForgejoAnswers.Outcome);

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="sha"/> is blank.</exception>
    public async Task<IReadOnlyList<CommitCheck>> ReadChecks(string sha, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sha);
        return await ReadAll(
            page => string.Create(CultureInfo.InvariantCulture, $"commits/{Uri.EscapeDataString(sha)}/status?limit={ForgejoPager.PageSize}&page={page}"),
            static (root, answer) => ForgejoPager.Page(ForgejoAnswers.Checks(root), answer.Headers),
            "The statuses of commit " + sha,
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
    public async Task<ForgeBranch?> FindBranch(string name, CancellationToken cancellationToken)
    {
        var answer = await Send(HttpMethod.Get, BranchPath(name), HttpStatusCode.OK, null, cancellationToken, HttpStatusCode.NotFound).ConfigureAwait(false);
        return answer.Status == HttpStatusCode.NotFound ? null : Parse(answer, ForgejoAnswers.Branch);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="headSha"/> or <paramref name="baseSha"/> is blank.</exception>
    public async Task<int> CountBehind(string headSha, string baseSha, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(headSha);
        ArgumentException.ThrowIfNullOrWhiteSpace(baseSha);
        var answer = await Send(HttpMethod.Get, $"compare/{Uri.EscapeDataString(headSha)}...{Uri.EscapeDataString(baseSha)}", HttpStatusCode.OK, null, cancellationToken).ConfigureAwait(false);
        return Parse(answer, static root => root.GetProperty("total_commits").GetInt32());
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ActionTask>> ListTasks(CancellationToken cancellationToken) =>
        await ReadAll(
            page => string.Create(CultureInfo.InvariantCulture, $"actions/tasks?limit={ForgejoPager.PageSize}&page={page}"),
            static (root, answer) =>
            {
                // WHY: the list is an envelope with its own count, and Forgejo sends no paging header for it.
                var (tasks, total) = ForgejoAnswers.Tasks(root);
                var page = ForgejoPager.Page(tasks, answer.Headers);
                return page.Link is null && page.TotalCount is null ? page with { TotalCount = total } : page;
            },
            "The action tasks",
            cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    public async Task Merge(long number, MergeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var body = ForgejoAnswers.Json(writer =>
        {
            writer.WriteString("Do", request.Style switch
            {
                MergeStyle.Merge => "merge",
                MergeStyle.Squash => "squash",
                MergeStyle.FastForwardOnly => "fast-forward-only",
                _ => throw new ArgumentOutOfRangeException(nameof(request), request.Style, "The merge style is not known."),
            });
            writer.WriteString("head_commit_id", request.HeadSha);
            writer.WriteBoolean("delete_branch_after_merge", request.DeleteBranch);
        });
        await Send(HttpMethod.Post, PullPath(number) + "/merge", HttpStatusCode.OK, body, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="pullRequest"/> is <see langword="null"/>.</exception>
    public async Task<long> Open(NewPullRequest pullRequest, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pullRequest);
        var body = ForgejoAnswers.Json(writer =>
        {
            writer.WriteString("title", pullRequest.Title);
            writer.WriteString("body", pullRequest.Body);
            writer.WriteString("head", pullRequest.Head);
            writer.WriteString("base", pullRequest.Base);
        });
        return Parse(
            await Send(HttpMethod.Post, "pulls", HttpStatusCode.Created, body, cancellationToken).ConfigureAwait(false),
            static root => root.GetProperty("number").GetInt64());
    }

    /// <inheritdoc />
    public async Task Close(long number, CancellationToken cancellationToken) =>
        await Send(HttpMethod.Patch, PullPath(number), HttpStatusCode.Created, ForgejoAnswers.Json(static writer => writer.WriteString("state", "closed")), cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    public async Task Comment(long number, string body, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        await Send(
            HttpMethod.Post,
            string.Create(CultureInfo.InvariantCulture, $"issues/{number}/comments"),
            HttpStatusCode.Created,
            ForgejoAnswers.Json(writer => writer.WriteString("body", body)),
            cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException"><paramref name="name"/> is blank.</exception>
    public async Task DeleteBranch(string name, CancellationToken cancellationToken) =>
        await Send(HttpMethod.Delete, BranchPath(name), HttpStatusCode.NoContent, null, cancellationToken).ConfigureAwait(false);

    private static string PullPath(long number) => string.Create(CultureInfo.InvariantCulture, $"pulls/{number}");

    // A branch name can hold '/', which the route keeps; every segment is escaped, so the name adds no query and no other path.
    private static string BranchPath(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return "branches/" + string.Join('/', name.Split('/').Select(Uri.EscapeDataString));
    }

    private static T Parse<T>(ForgeAnswer answer, Func<JsonElement, T> read)
    {
        try
        {
            using var document = JsonDocument.Parse(answer.Content);
            return read(document.RootElement);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {
            // WHY: the exception can quote the answer, so it is dropped.
            throw new ForgeException($"{Operation} returned an invalid response.");
        }
    }

    private async Task<IReadOnlyList<T>> ReadAll<T>(Func<int, string> path, Func<JsonElement, ForgeAnswer, ForgejoPage<T>> read, string description, CancellationToken cancellationToken)
    {
        try
        {
            return await ForgejoPager.ReadAll(
                async (page, ct) =>
                {
                    var answer = await Send(HttpMethod.Get, path(page), HttpStatusCode.OK, null, ct).ConfigureAwait(false);
                    return Parse(answer, root => read(root, answer));
                },
                MaxPages,
                $"{description} of {Repository}",
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidDataException exception)
        {
            throw new ForgeException(exception.Message, exception);
        }
    }

    private async Task<ForgeAnswer> Send(HttpMethod method, string path, HttpStatusCode expected, byte[]? body, CancellationToken cancellationToken, HttpStatusCode? handled = null)
    {
        var request = new ForgeRequest(method, new Uri(_client.BaseAddress!, _path + path), expected)
        {
            Body = body,
            Handled = handled,
            FailureDetail = $": {method} {path.Split('?')[0]}.",
        };
        try
        {
            return await _http.Send(_client, request, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            throw new ForgeException(exception.Message, exception);
        }
    }
}
