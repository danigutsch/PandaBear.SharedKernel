using System.Net;
using System.Text.Json;

namespace SharedKernel.GitHubApp;

/// <summary>
/// Replays local commits onto a remote branch through the <c>createCommitOnBranch</c> GraphQL mutation. GitHub signs a
/// commit made that way when the request is authenticated as an App and names no author, committer, or signature, so the
/// author is the App's bot identity and the committer is GitHub; neither can be set here. The mutation has no file modes,
/// so a commit that sets, keeps or drops an executable bit is made through the Git database endpoints, which GitHub signs
/// the same way, and the branch moves to it only when GitHub reports the signature as verified.
/// </summary>
public sealed class BranchPublisher
{
    private const string DeletedOid = "0000000000000000000000000000000000000000";
    private const string RepositoryIdQuery = "query($o:String!,$n:String!){repository(owner:$o,name:$n){id}}";
    private const string UpdateRefsMutation = "mutation($input:UpdateRefsInput!){updateRefs(input:$input){clientMutationId}}";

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
    /// A branch that exists must already be at <paramref name="baseId"/>. When the first commit fails, a branch that this
    /// call created is deleted in one <c>updateRefs</c> mutation that requires it to be at <paramref name="baseId"/> still,
    /// so a commit that another writer added meanwhile is never removed; the message of the failure says whether the
    /// branch was deleted or left in place. A run that is canceled before its first commit tries the same removal.
    /// </summary>
    /// <param name="baseId">The commit that exists on the remote and that the first commit builds on.</param>
    /// <param name="commits">The commits, oldest first.</param>
    /// <param name="readBlob">Reads the content of a blob by its Git object id.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The remote commit that each local commit became.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">The branch exists elsewhere, or the branch cannot be created before any commit.</exception>
    /// <exception cref="PublishFailedException">
    /// An API call fails after the commits listed in its <see cref="PublishFailedException.Published"/>. The message names
    /// the error types that GitHub returned for a rejected commit, never its answer, and the <c>workflows</c> permission
    /// when the commit changes a file under <see cref="PlannedCommit.WorkflowDirectory"/>.
    /// </exception>
    public async Task<IReadOnlyList<PublishedCommit>> Publish(string baseId, IReadOnlyList<PlannedCommit> commits, Func<string, CancellationToken, Task<byte[]>> readBlob, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(baseId);
        ArgumentNullException.ThrowIfNull(commits);
        ArgumentNullException.ThrowIfNull(readBlob);
        var created = await EnsureBranch(baseId, cancellationToken).ConfigureAwait(false);
        var head = baseId;
        var published = new List<PublishedCommit>();
        try
        {
            foreach (var commit in commits)
            {
                head = await CreateCommit(commit, head, readBlob, cancellationToken).ConfigureAwait(false);
                published.Add(new PublishedCommit(commit.Id, head));
            }
        }
        catch (OperationCanceledException) when (created && published.Count == 0)
        {
            _ = await RemoveCreatedBranch(baseId).ConfigureAwait(false);
            throw;
        }
        catch (GitHubAppException exception)
        {
            var permission = commits[published.Count].ChangesWorkflows ? $" The commit changes a file under {PlannedCommit.WorkflowDirectory}, which the token may do only with the workflows permission." : string.Empty;
            var removal = created && published.Count == 0 ? await RemoveCreatedBranch(baseId).ConfigureAwait(false) : string.Empty;
            throw new PublishFailedException($"{exception.Message}{permission} {published.Count} of {commits.Count} commits were published before the failure.{removal}", published, exception);
        }

        return published;
    }

    /// <summary>Deletes the branch whatever it points at, for a scratch branch that only the caller writes; a branch that does not exist is not a failure.</summary>
    /// <exception cref="GitHubAppException">GitHub refuses the request or cannot be reached.</exception>
    internal async Task DeleteBranch(CancellationToken cancellationToken)
    {
        var request = GitHubCall.Request(HttpMethod.Delete, $"repos/{_target.Repository}/git/refs/heads/{_target.Branch}", HttpStatusCode.NoContent) with { Handled = HttpStatusCode.NotFound };
        _ = await GitHubCall.Send(_client, $"removal of the branch {_target.Branch}", request, _token, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> RemoveCreatedBranch(string baseId)
    {
        try
        {
            await DeleteBranchAt(baseId, CancellationToken.None).ConfigureAwait(false);
            return $" The branch {_target.Branch}, which this run created, was deleted.";
        }
        catch (GitHubAppException exception)
        {
            return $" The branch {_target.Branch}, which this run created, was left in place: {exception.Message}";
        }
    }

    private async Task DeleteBranchAt(string baseId, CancellationToken cancellationToken)
    {
        using var answer = await MoveBranch("branch removal", baseId, DeletedOid, cancellationToken).ConfigureAwait(false);
        if (JsonText.GraphqlErrors(answer.RootElement) is { } errors)
        {
            throw new GitHubAppException($"GitHub did not delete it at the base commit and answered {errors}; it holds another commit, or the token may not delete it.");
        }

        if (!IsMoved(answer))
        {
            throw new GitHubAppException("GitHub did not confirm that it deleted the branch.");
        }
    }

    private static bool IsMoved(JsonDocument answer) => JsonText.Find(answer.RootElement, "data", "updateRefs") is { ValueKind: JsonValueKind.Object };

    /// <summary>Moves the branch from one commit to another in one mutation, which fails when the branch is at any other commit.</summary>
    private async Task<JsonDocument> MoveBranch(string operation, string before, string after, CancellationToken cancellationToken)
    {
        var parts = _target.Repository.Split('/');
        using var repository = await Graphql("repository lookup", RepositoryIdQuery, writer =>
        {
            writer.WriteString("o", parts[0]);
            writer.WriteString("n", parts[1]);
        }, cancellationToken).ConfigureAwait(false);
        var repositoryId = JsonText.FindString(repository.RootElement, "data", "repository", "id")
            ?? throw new GitHubAppException("GitHub did not return the repository, so the branch was not changed.");
        return await Graphql(operation, UpdateRefsMutation, writer =>
        {
            writer.WriteStartObject("input");
            writer.WriteString("repositoryId", repositoryId);
            writer.WriteStartArray("refUpdates");
            writer.WriteStartObject();
            writer.WriteString("name", "refs/heads/" + _target.Branch);
            writer.WriteString("beforeOid", before);
            writer.WriteString("afterOid", after);
            writer.WriteEndObject();
            writer.WriteEndArray();
            writer.WriteEndObject();
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<JsonDocument> Graphql(string operation, string query, Action<Utf8JsonWriter> variables, CancellationToken cancellationToken)
    {
        var json = JsonText.Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("query", query);
            writer.WriteStartObject("variables");
            variables(writer);
            writer.WriteEndObject();
            writer.WriteEndObject();
        });
        var answer = await GitHubCall.Send(_client, operation, GitHubCall.Request(HttpMethod.Post, "graphql", HttpStatusCode.OK, json), _token, cancellationToken).ConfigureAwait(false);
        return JsonText.Parse(answer.Content);
    }

    private async Task<bool> EnsureBranch(string baseId, CancellationToken cancellationToken)
    {
        var request = GitHubCall.Request(HttpMethod.Get, $"repos/{_target.Repository}/git/ref/heads/{_target.Branch}", HttpStatusCode.OK) with { Handled = HttpStatusCode.NotFound };
        var answer = await GitHubCall.Send(_client, "branch lookup", request, _token, cancellationToken).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.NotFound)
        {
            await CreateBranch(baseId, cancellationToken).ConfigureAwait(false);
            return true;
        }

        using var document = JsonText.Parse(answer.Content);
        return JsonText.FindString(document.RootElement, "object", "sha") == baseId
            ? false
            : throw new GitHubAppException("The remote branch exists and is not at the base commit; publish to a new branch name.");
    }

    private async Task CreateBranch(string baseId, CancellationToken cancellationToken)
    {
        var json = JsonText.Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("ref", "refs/heads/" + _target.Branch);
            writer.WriteString("sha", baseId);
            writer.WriteEndObject();
        });
        var request = GitHubCall.Request(HttpMethod.Post, $"repos/{_target.Repository}/git/refs", HttpStatusCode.Created, json) with { FailureDetail = " (with HTTP 422, the base commit is not on the remote)." };
        _ = await GitHubCall.Send(_client, "branch creation", request, _token, cancellationToken).ConfigureAwait(false);
    }

    private async Task<string> CreateCommit(PlannedCommit commit, string expectedHead, Func<string, CancellationToken, Task<byte[]>> readBlob, CancellationToken cancellationToken)
    {
        if (commit.Changes.Any(static change => change.HasExecutableMode))
        {
            return await CreateCommitWithModes(commit, expectedHead, readBlob, cancellationToken).ConfigureAwait(false);
        }

        var body = await CommitMutation.Build(_target, commit, expectedHead, readBlob, cancellationToken).ConfigureAwait(false);
        var answer = await GitHubCall.Send(_client, "commit creation", GitHubCall.Request(HttpMethod.Post, "graphql", HttpStatusCode.OK, body), _token, cancellationToken).ConfigureAwait(false);
        using var document = JsonText.Parse(answer.Content);
        if (JsonText.GraphqlErrors(document.RootElement) is { } errors)
        {
            throw new GitHubAppException($"GitHub rejected the commit {commit.Id} {errors}.");
        }

        return JsonText.FindString(document.RootElement, "data", "createCommitOnBranch", "commit", "oid")
            ?? throw new GitHubAppException($"GitHub returned no commit id for the commit {commit.Id}.");
    }

    private async Task<string> CreateCommitWithModes(PlannedCommit commit, string expectedHead, Func<string, CancellationToken, Task<byte[]>> readBlob, CancellationToken cancellationToken)
    {
        var created = await new CommitTree(_client, _token, _target.Repository).Create(commit, expectedHead, readBlob, cancellationToken).ConfigureAwait(false);
        using var answer = await MoveBranch("branch update", expectedHead, created, cancellationToken).ConfigureAwait(false);
        return JsonText.GraphqlErrors(answer.RootElement) is { } errors
            ? throw new GitHubAppException($"GitHub rejected the commit {commit.Id} {errors}.")
            : IsMoved(answer)
                ? created
                : throw new GitHubAppException($"GitHub did not confirm that the branch moved to the commit {commit.Id}.");
    }
}
