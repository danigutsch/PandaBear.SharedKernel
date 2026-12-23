using System.Net;
using System.Text.Json;

namespace SharedKernel.GitHubApp;

/// <summary>
/// Replays local commits onto a remote branch through the <c>createCommitOnBranch</c> GraphQL mutation. GitHub signs a
/// commit made that way when the request is authenticated as an App and names no author, committer, or signature, so the
/// author is the App's bot identity and the committer is GitHub; neither can be set here.
/// </summary>
public sealed class BranchPublisher
{
    private readonly HttpClient _client;
    private readonly string _token;
    private readonly BranchTarget _target;

    /// <summary>Creates a publisher for one branch.</summary>
    /// <param name="client">Sends the requests. The caller sets its <c>User-Agent</c>.</param>
    /// <param name="token">An installation token with <c>contents: write</c>. It is sent only as a bearer credential.</param>
    /// <param name="target">The repository and branch.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or white space.</exception>
    public BranchPublisher(HttpClient client, string token, BranchTarget target)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentNullException.ThrowIfNull(target);
        _client = client;
        _token = token;
        _target = target;
    }

    /// <summary>
    /// Creates the branch at <paramref name="baseId"/> when it does not exist, then publishes the commits one by one, each
    /// with the id of the previous remote commit as <c>expectedHeadOid</c>, so that a concurrent change fails the run.
    /// A branch that exists must already be at <paramref name="baseId"/>.
    /// </summary>
    /// <param name="baseId">The commit that exists on the remote and that the first commit builds on.</param>
    /// <param name="commits">The commits, oldest first.</param>
    /// <param name="readBlob">Reads the content of a blob by its Git object id.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The remote commit that each local commit became.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">The branch exists elsewhere, or the branch cannot be created before any commit.</exception>
    /// <exception cref="PublishFailedException">An API call fails after the commits listed in its <see cref="PublishFailedException.Published"/>.</exception>
    public async Task<IReadOnlyList<PublishedCommit>> Publish(string baseId, IReadOnlyList<PlannedCommit> commits, Func<string, CancellationToken, Task<byte[]>> readBlob, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(baseId);
        ArgumentNullException.ThrowIfNull(commits);
        ArgumentNullException.ThrowIfNull(readBlob);
        var head = await EnsureBranch(baseId, cancellationToken).ConfigureAwait(false);
        var published = new List<PublishedCommit>();
        try
        {
            foreach (var commit in commits)
            {
                head = await CreateCommit(commit, head, readBlob, cancellationToken).ConfigureAwait(false);
                published.Add(new PublishedCommit(commit.Id, head));
            }
        }
        catch (GitHubAppException exception)
        {
            throw new PublishFailedException($"{exception.Message} {published.Count} of {commits.Count} commits were published before the failure.", published, exception);
        }

        return published;
    }

    private async Task<string> EnsureBranch(string baseId, CancellationToken cancellationToken)
    {
        var request = new ApiRequest("branch lookup", HttpMethod.Get, $"repos/{_target.Repository}/git/ref/heads/{_target.Branch}", null);
        var answer = await GitHubCall.Send(_client, request, _token, [HttpStatusCode.OK, HttpStatusCode.NotFound], cancellationToken).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.NotFound)
        {
            return await CreateBranch(baseId, cancellationToken).ConfigureAwait(false);
        }

        using var document = answer.Json();
        return JsonText.FindString(document.RootElement, "object", "sha") == baseId
            ? baseId
            : throw new GitHubAppException("The remote branch exists and is not at the base commit; publish to a new branch name.");
    }

    private async Task<string> CreateBranch(string baseId, CancellationToken cancellationToken)
    {
        var json = JsonText.Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("ref", "refs/heads/" + _target.Branch);
            writer.WriteString("sha", baseId);
            writer.WriteEndObject();
        });
        var request = new ApiRequest("branch creation (the base commit must exist on the remote)", HttpMethod.Post, $"repos/{_target.Repository}/git/refs", json);
        _ = await GitHubCall.Send(_client, request, _token, [HttpStatusCode.Created], cancellationToken).ConfigureAwait(false);
        return baseId;
    }

    private async Task<string> CreateCommit(PlannedCommit commit, string expectedHead, Func<string, CancellationToken, Task<byte[]>> readBlob, CancellationToken cancellationToken)
    {
        var body = await CommitMutation.Build(_target, commit, expectedHead, readBlob, cancellationToken).ConfigureAwait(false);
        var request = new ApiRequest("commit creation", HttpMethod.Post, "graphql", body);
        var answer = await GitHubCall.Send(_client, request, _token, [HttpStatusCode.OK], cancellationToken).ConfigureAwait(false);
        using var document = answer.Json();
        var root = document.RootElement;
        return root.ValueKind is JsonValueKind.Object && !root.TryGetProperty("errors", out _) && JsonText.FindString(root, "data", "createCommitOnBranch", "commit", "oid") is { } id
            ? id
            : throw new GitHubAppException($"GitHub rejected the commit {commit.Id}, for example because the branch changed since the last commit.");
    }
}
