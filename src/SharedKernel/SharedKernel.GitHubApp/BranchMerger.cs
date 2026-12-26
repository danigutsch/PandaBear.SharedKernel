using System.Net;
using System.Text.Json;
using SharedKernel.Repositories;

namespace SharedKernel.GitHubApp;

/// <summary>
/// Merges a branch into another branch of the same repository through <c>POST /repos/{owner}/{repo}/merges</c>, so that
/// the merge commit is made and signed by GitHub and the branch moves forward without a forced update. GitHub makes the
/// merge only when it has no conflict; this class resolves none.
/// </summary>
public sealed class BranchMerger
{
    private readonly HttpClient _client;
    private readonly string _token;
    private readonly BranchTarget _target;

    /// <summary>Creates a merger for the branch that receives the merge.</summary>
    /// <param name="client">Sends the requests. The caller sets its <c>User-Agent</c>.</param>
    /// <param name="token">An installation token with <c>contents: write</c>. It is sent only as a bearer credential.</param>
    /// <param name="target">The repository and the branch that receives the merge.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="token"/> is empty or white space.</exception>
    public BranchMerger(HttpClient client, string token, BranchTarget target)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(token);
        ArgumentNullException.ThrowIfNull(target);
        _client = client;
        _token = token;
        _target = target;
    }

    /// <summary>Gets the branch that receives the merge, without <c>refs/heads/</c>.</summary>
    public string Branch => _target.Branch;

    /// <summary>
    /// Merges the commit <paramref name="fromTip"/> of the branch <paramref name="from"/> into the branch. Both remote
    /// branches must be at the commits that the caller read, and nothing is sent when one is not. The merges endpoint
    /// takes no expected commit, so a branch that moves between that check and the merge is found afterwards: the
    /// parents of the merge commit must be <paramref name="branchTip"/> and <paramref name="fromTip"/>.
    /// </summary>
    /// <param name="from">The branch to merge, without <c>refs/heads/</c>.</param>
    /// <param name="branchTip">The commit that the caller read as the tip of the receiving branch.</param>
    /// <param name="fromTip">The commit that the caller read as the tip of <paramref name="from"/>.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <returns>The merge commit, or <see langword="null"/> when GitHub reports that the branch already holds <paramref name="fromTip"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException">
    /// <paramref name="from"/> is no plain branch name, a branch does not exist or is at another commit, GitHub reports
    /// a conflict or refuses the request, or the merge commit has other parents than the two commits.
    /// </exception>
    public async Task<MergedCommit?> Merge(string from, string branchTip, string fromTip, CancellationToken cancellationToken)
    {
        await RequireTips(from, branchTip, fromTip, cancellationToken).ConfigureAwait(false);
        var source = BranchTarget.Create(_target.Repository, from).Branch;
        var json = JsonText.Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("base", _target.Branch);
            writer.WriteString("head", fromTip);
            writer.WriteString("commit_message", $"Merge branch '{source}' into {_target.Branch}");
            writer.WriteEndObject();
        });
        var request = GitHubCall.Request(HttpMethod.Post, $"repos/{_target.Repository}/merges", HttpStatusCode.Created, json) with { Handled = HttpStatusCode.NoContent };
        var answer = await Send(source, request, cancellationToken).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.NoContent)
        {
            return null;
        }

        using var document = JsonText.Parse(answer.Content);
        var root = document.RootElement;
        var id = ObjectId(root, "sha") ?? throw new GitHubAppException("GitHub returned no id for the merge commit.");
        var tree = ObjectId(root, "commit", "tree", "sha") ?? throw new GitHubAppException($"GitHub returned no tree for the merge commit {id}.");
        return Parents(root) is [var first, var second] && first == branchTip && second == fromTip
            ? new MergedCommit(id, tree, JsonText.FindTrue(root, "commit", "verification", "verified"))
            : throw new GitHubAppException($"The merge commit {id} is on the branch {_target.Branch}, and its parents are not the two commits that were read: a branch moved during the merge. Inspect the branch before using it.");
    }

    /// <summary>Requires both remote branches to be at the commits that the caller read, and sends nothing else.</summary>
    /// <param name="from">The branch to merge, without <c>refs/heads/</c>.</param>
    /// <param name="branchTip">The commit that the caller read as the tip of the receiving branch.</param>
    /// <param name="fromTip">The commit that the caller read as the tip of <paramref name="from"/>.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="GitHubAppException"><paramref name="from"/> is no plain branch name, a branch does not exist or is at another commit, or GitHub refuses a request.</exception>
    public async Task RequireTips(string from, string branchTip, string fromTip, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(branchTip);
        ArgumentNullException.ThrowIfNull(fromTip);
        var source = BranchTarget.Create(_target.Repository, from).Branch;
        await RequireTip(_target.Branch, branchTip, cancellationToken).ConfigureAwait(false);
        await RequireTip(source, fromTip, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the Git object id at <paramref name="path"/>, or <see langword="null"/> when the value is none, so that no other text of the answer reaches a message.</summary>
    private static string? ObjectId(JsonElement root, params string[] path) =>
        JsonText.FindString(root, path) is { Length: 40 or 64 } value && value.All(char.IsAsciiHexDigitLower) ? value : null;

    private static string?[] Parents(JsonElement root) =>
        JsonText.Find(root, "parents") is { ValueKind: JsonValueKind.Array } parents
            ? [.. parents.EnumerateArray().Select(static parent => JsonText.FindString(parent, "sha"))]
            : [];

    private async Task<ForgeAnswer> Send(string source, ForgeRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return await GitHubCall.Send(_client, "merge", request, _token, cancellationToken).ConfigureAwait(false);
        }
        catch (GitHubAppException exception) when (exception.StatusCode == HttpStatusCode.Conflict)
        {
            throw new GitHubAppException($"GitHub cannot merge {source} into {_target.Branch} without a conflict, and this command resolves none.", exception) { StatusCode = exception.StatusCode };
        }
    }

    private async Task RequireTip(string branch, string expected, CancellationToken cancellationToken)
    {
        var request = GitHubCall.Request(HttpMethod.Get, $"repos/{_target.Repository}/git/ref/heads/{branch}", HttpStatusCode.OK) with { Handled = HttpStatusCode.NotFound };
        var answer = await GitHubCall.Send(_client, "branch lookup", request, _token, cancellationToken).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.NotFound)
        {
            throw new GitHubAppException($"The remote branch {branch} does not exist.");
        }

        using var document = JsonText.Parse(answer.Content);
        if (JsonText.FindString(document.RootElement, "object", "sha") != expected)
        {
            throw new GitHubAppException($"The remote branch {branch} is not at {expected}, the commit that was read locally. Fetch and run the command again.");
        }
    }
}
