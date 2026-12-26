using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using SharedKernel.GitHub;
using SharedKernel.IO;

namespace SharedKernel.CI.GitHub;

/// <summary>
/// Reruns workflow runs of a GitHub repository, a cancelled duplicate or the pull request runs of a commit, through the
/// <see href="https://docs.github.com/rest/actions/workflow-runs">REST workflow runs API</see>. Each request has a
/// one-minute timeout, and nothing is retried.
/// </summary>
public sealed class GitHubWorkflowRuns : IDisposable
{
    private const int MaxBodyBytes = 16 * 1024 * 1024;

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes(1);

    private readonly HttpClient _client;
    private readonly string _owner;
    private readonly string _repository;
    private readonly string _repositoryUri;

    /// <summary>Creates the client of the workflow runs of <paramref name="repository"/>.</summary>
    /// <param name="handler">Sends the requests; this object disposes it. It should refuse redirects, so the token never reaches another address.</param>
    /// <param name="repository">The repository as <c>owner/name</c>.</param>
    /// <param name="userAgent">Names the caller, such as <c>sharedkernel-ci/1.0</c>.</param>
    /// <param name="token">The token from <see cref="GitHubToken.Find"/>. It needs <c>actions: write</c>, and <c>pull-requests: read</c> for a private repository.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="repository"/> is not <c>owner/name</c>, or <paramref name="token"/> is empty.</exception>
    public GitHubWorkflowRuns(HttpMessageHandler handler, string repository, ProductInfoHeaderValue userAgent, string token)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ArgumentNullException.ThrowIfNull(repository);
        ArgumentNullException.ThrowIfNull(userAgent);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        var (owner, name) = GitHubRepositoryName.Parse(repository, nameof(repository));
        _owner = owner;
        _repository = repository;
        _repositoryUri = "https://api.github.com/repos/" + Uri.EscapeDataString(owner) + "/" + Uri.EscapeDataString(name);
        _client = GitHubApiClient.Create(handler, userAgent, token);
        _client.Timeout = Timeout.InfiniteTimeSpan;
    }

    /// <summary>
    /// Reruns the whole workflow run <paramref name="runId"/> when it is a cancelled duplicate that decides a required check of an
    /// open pull request, and otherwise changes nothing. Such a run is a cancelled <c>pull_request</c> run of a branch of
    /// this repository, below its third attempt, the newest run of its workflow on its head commit, with an older run of
    /// that workflow on the same commit that was still alive when it started, and its commit is still the head of an open pull
    /// request. Runs that were skipped as a whole decide nothing and are ignored.
    /// </summary>
    /// <param name="runId">The ID of the run.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <returns>Whether the run was rerun, and why.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="runId"/> is not positive.</exception>
    /// <exception cref="HttpRequestException">GitHub refused a request, or the connection failed.</exception>
    /// <exception cref="InvalidDataException">GitHub returned an answer that is not valid or too large.</exception>
    /// <exception cref="TimeoutException">A request took too long.</exception>
    public async Task<CancelledRunOutcome> RerunCancelledDuplicate(long runId, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runId);
        var runUri = string.Create(CultureInfo.InvariantCulture, $"{_repositoryUri}/actions/runs/{runId}");
        var run = await Get(runUri, WorkflowRunJsonContext.Default.WorkflowRun, ct).ConfigureAwait(false);

        // WHY: The pull request head is read last, right before the rerun, because the rerun of a superseded commit would cancel the run of the new one.
        var refusal = CancelledRunDecision.RefuseRun(run, _repository)
            ?? CancelledRunDecision.RefuseAmong(run, await ListSiblings(run, ct).ConfigureAwait(false))
            ?? CancelledRunDecision.RefuseSuperseded(run, await ListOpenPullRequests(run, ct).ConfigureAwait(false));
        if (refusal is not null)
        {
            return new(false, refusal);
        }

        await Send(HttpMethod.Post, runUri + "/rerun", HttpStatusCode.Created, ct).ConfigureAwait(false);
        return new(true, string.Create(CultureInfo.InvariantCulture, $"it is the newest run of its workflow on the pull request head, and an older run on the same commit was still alive when attempt {run.RunAttempt} started"));
    }

    /// <summary>
    /// Reruns, as a whole, the newest <c>pull_request</c> run of each of <paramref name="workflows"/> on the commit
    /// <paramref name="headSha"/>, so the required checks of a pull request with that head are decided again. A run that has
    /// not completed is left to finish, and a workflow without such a run is reported. The newest run is taken from the 100 newest
    /// <c>pull_request</c> runs of the commit, which one request lists.
    /// </summary>
    /// <param name="headSha">The head commit of the pull request.</param>
    /// <param name="workflows">The names of the workflows, as their <c>name</c> keys spell them. A name that is repeated counts once.</param>
    /// <param name="ct">Cancels the requests.</param>
    /// <returns>What was done for each workflow, in the order of <paramref name="workflows"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="HttpRequestException">GitHub refused a request, or the connection failed. Runs of earlier workflows stay rerun.</exception>
    /// <exception cref="InvalidDataException">GitHub returned an answer that is not valid or too large.</exception>
    /// <exception cref="TimeoutException">A request took too long.</exception>
    public async Task<IReadOnlyList<PullRequestRunOutcome>> RerunPullRequestRuns(string headSha, IReadOnlyList<string> workflows, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(headSha);
        ArgumentNullException.ThrowIfNull(workflows);
        var uri = $"{_repositoryUri}/actions/runs?event=pull_request&head_sha={Uri.EscapeDataString(headSha)}&per_page=100";
        var page = await Get(uri, WorkflowRunJsonContext.Default.WorkflowRunPage, ct).ConfigureAwait(false);
        var outcomes = new List<PullRequestRunOutcome>();
        foreach (var workflow in workflows.Distinct(StringComparer.Ordinal))
        {
            var newest = page.WorkflowRuns.Where(run => run.Name == workflow).MaxBy(static run => run.Id);
            if (newest is { Status: "completed" })
            {
                var rerunUri = string.Create(CultureInfo.InvariantCulture, $"{_repositoryUri}/actions/runs/{newest.Id}/rerun");
                await Send(HttpMethod.Post, rerunUri, HttpStatusCode.Created, ct).ConfigureAwait(false);
            }

            outcomes.Add(new(workflow, newest?.Id, newest is { Status: "completed" }));
        }

        return outcomes;
    }

    /// <summary>Disposes the client and its handler.</summary>
    public void Dispose() => _client.Dispose();

    // WHY: One page of the 100 newest runs is enough, because a run that it leaves out is not the newest and is refused as such.
    private async Task<IReadOnlyList<WorkflowRun>> ListSiblings(WorkflowRun run, CancellationToken ct)
    {
        var uri = string.Create(
            CultureInfo.InvariantCulture,
            $"{_repositoryUri}/actions/workflows/{run.WorkflowId}/runs?event=pull_request&head_sha={Uri.EscapeDataString(run.HeadSha)}&per_page=100");
        var page = await Get(uri, WorkflowRunJsonContext.Default.WorkflowRunPage, ct).ConfigureAwait(false);
        return page.WorkflowRuns;
    }

    private async Task<IReadOnlyList<OpenPullRequest>> ListOpenPullRequests(WorkflowRun run, CancellationToken ct) =>
        await Get(
            $"{_repositoryUri}/pulls?state=open&head={Uri.EscapeDataString(_owner + ":" + run.HeadBranch)}&per_page=100",
            WorkflowRunJsonContext.Default.OpenPullRequestArray,
            ct).ConfigureAwait(false);

    private async Task<T> Get<T>(string uri, JsonTypeInfo<T> type, CancellationToken ct)
        where T : class
    {
        var body = await Send(HttpMethod.Get, uri, HttpStatusCode.OK, ct).ConfigureAwait(false);
        try
        {
            return JsonSerializer.Deserialize(body, type) ?? throw new InvalidDataException($"GET {uri} returned null.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"GET {uri} returned an answer that is not valid: {exception.Message}", exception);
        }
    }

    private async Task<byte[]> Send(HttpMethod method, string uri, HttpStatusCode expected, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(RequestTimeout);
        try
        {
            using var request = new HttpRequestMessage(method, new Uri(uri));
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            if (response.StatusCode != expected)
            {
                throw new HttpRequestException(
                    string.Create(CultureInfo.InvariantCulture, $"{method} {uri} returned {(int)response.StatusCode} {response.StatusCode}."), null, response.StatusCode);
            }

            return await BoundedReader.ReadContent(response.Content, MaxBodyBytes, timeout.Token).ConfigureAwait(false)
                ?? throw new InvalidDataException($"{method} {uri} returned more than {MaxBodyBytes} bytes.");
        }
        catch (OperationCanceledException exception) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException(
                string.Create(CultureInfo.InvariantCulture, $"{method} {uri} did not finish within {RequestTimeout.TotalSeconds} seconds."), exception);
        }
    }
}
