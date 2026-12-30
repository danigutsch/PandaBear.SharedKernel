using System.Net;
using System.Text;
using System.Text.Json;
using SharedKernel.Repositories;

namespace SharedKernel.GitHubApp;

/// <summary>
/// Makes one commit with file modes through the Git database endpoints of the REST API. GitHub signs it like a commit of
/// <c>createCommitOnBranch</c>, because the request is authenticated as an App and names no author, committer, or signature.
/// No branch refers to the commit until the caller moves one to it.
/// </summary>
/// <param name="client">Sends the requests.</param>
/// <param name="token">The installation token.</param>
/// <param name="repository">The repository as <c>owner/name</c>.</param>
internal sealed class CommitTree(HttpClient client, string token, string repository)
{
    private const string Executable = "100755";
    private const string Regular = "100644";
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Makes the commit on top of <paramref name="parent"/> and returns its id.</summary>
    /// <exception cref="GitHubAppException">GitHub refuses a request, makes other files than the local ones, or did not sign the commit.</exception>
    public async Task<string> Create(PlannedCommit commit, string parent, Func<string, CancellationToken, Task<byte[]>> readBlob, CancellationToken cancellationToken)
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var blob in commit.Changes.Select(static change => change.BlobId).OfType<string>().Distinct(StringComparer.Ordinal))
        {
            var content = await readBlob(blob, cancellationToken).ConfigureAwait(false);
            if (Text(content) is { } text)
            {
                texts[blob] = text;
            }
            else
            {
                await StoreBlob(content, cancellationToken).ConfigureAwait(false);
            }
        }

        using var parentAnswer = await Send("commit lookup", GitHubCall.Request(HttpMethod.Get, $"repos/{repository}/git/commits/{parent}", HttpStatusCode.OK), cancellationToken).ConfigureAwait(false);
        var baseTree = Id(parentAnswer.RootElement, commit, "tree", "sha");
        using var treeAnswer = await Post("tree creation", "trees", writer => WriteTree(writer, baseTree, commit.Changes, texts), cancellationToken).ConfigureAwait(false);
        var tree = Id(treeAnswer.RootElement, commit, "sha");
        if (commit.TreeId is not null && commit.TreeId != tree)
        {
            throw new GitHubAppException($"GitHub made other files than those of the commit {commit.Id}, so the branch was not moved.");
        }

        using var answer = await Post("commit creation", "commits", writer =>
        {
            writer.WriteString("message", commit.Body is null ? commit.Headline : $"{commit.Headline}\n\n{commit.Body}");
            writer.WriteString("tree", tree);
            writer.WriteStartArray("parents");
            writer.WriteStringValue(parent);
            writer.WriteEndArray();
        }, cancellationToken).ConfigureAwait(false);
        return JsonText.FindTrue(answer.RootElement, "verification", "verified")
            ? Id(answer.RootElement, commit, "sha")
            : throw new GitHubAppException($"GitHub did not sign the commit {commit.Id}, so the branch was not moved to it. Only a token of an App makes signed commits.");
    }

    private static void WriteTree(Utf8JsonWriter writer, string baseTree, IReadOnlyList<FileChange> changes, Dictionary<string, string> texts)
    {
        writer.WriteString("base_tree", baseTree);
        writer.WriteStartArray("tree");

        // WHY: A removed file can stand where an added directory comes, so the removals go first.
        foreach (var change in changes.OrderByDescending(static change => change.IsDeletion))
        {
            writer.WriteStartObject();
            writer.WriteString("path", change.Path);
            writer.WriteString("mode", (change.IsDeletion ? change.WasExecutable : change.IsExecutable) ? Executable : Regular);
            writer.WriteString("type", "blob");
            if (change.BlobId is { } blob && texts.TryGetValue(blob, out var text))
            {
                writer.WriteString("content", text);
            }
            else
            {
                writer.WriteString("sha", change.BlobId);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static string Id(JsonElement root, PlannedCommit commit, params string[] path) =>
        JsonText.FindString(root, path) ?? throw new GitHubAppException($"GitHub returned no id while it made the commit {commit.Id}.");

    /// <summary>
    /// Returns the content as text, which travels in the tree request, or <see langword="null"/> when it is not UTF-8 text.
    /// A request for each file would meet GitHub's limit for requests that create content.
    /// </summary>
    private static string? Text(byte[] content)
    {
        try
        {
            return content.Contains((byte)0) ? null : StrictUtf8.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    private async Task StoreBlob(byte[] content, CancellationToken cancellationToken)
    {
        using var answer = await Post("file upload", "blobs", writer =>
        {
            writer.WriteBase64String("content", content);
            writer.WriteString("encoding", "base64");
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task<JsonDocument> Post(string operation, string kind, Action<Utf8JsonWriter> write, CancellationToken cancellationToken)
    {
        var json = JsonText.Write(writer =>
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        });
        return await Send(operation, GitHubCall.Request(HttpMethod.Post, $"repos/{repository}/git/{kind}", HttpStatusCode.Created, json), cancellationToken).ConfigureAwait(false);
    }

    private async Task<JsonDocument> Send(string operation, ForgeRequest request, CancellationToken cancellationToken)
    {
        var answer = await GitHubCall.Send(client, operation, request, token, cancellationToken).ConfigureAwait(false);
        return JsonText.Parse(answer.Content);
    }
}
