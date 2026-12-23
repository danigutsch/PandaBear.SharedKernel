using System.Text.Json;

namespace SharedKernel.GitHubApp;

/// <summary>Builds the request body of one <c>createCommitOnBranch</c> call.</summary>
internal static class CommitMutation
{
    private const string Query = "mutation($input: CreateCommitOnBranchInput!) { createCommitOnBranch(input: $input) { commit { oid } } }";

    /// <summary>
    /// Builds a body whose input holds only the fields that the mutation accepts and that GitHub signs: the branch, the
    /// expected head, the message, and the file changes. An author, committer, or signature is never present.
    /// </summary>
    internal static async Task<string> Build(BranchTarget target, PlannedCommit commit, string expectedHead, Func<string, CancellationToken, Task<byte[]>> readBlob, CancellationToken cancellationToken)
    {
        var additions = new List<(string Path, byte[] Content)>();
        foreach (var change in commit.Changes.Where(static change => !change.IsDeletion))
        {
            additions.Add((change.Path, await readBlob(change.BlobId!, cancellationToken).ConfigureAwait(false)));
        }

        return JsonText.Write(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("query", Query);
            writer.WriteStartObject("variables");
            writer.WriteStartObject("input");
            writer.WriteStartObject("branch");
            writer.WriteString("repositoryNameWithOwner", target.Repository);
            writer.WriteString("branchName", target.Branch);
            writer.WriteEndObject();
            writer.WriteString("expectedHeadOid", expectedHead);
            writer.WriteStartObject("message");
            writer.WriteString("headline", commit.Headline);
            if (commit.Body is not null)
            {
                writer.WriteString("body", commit.Body);
            }

            writer.WriteEndObject();
            WriteFileChanges(writer, additions, commit.Changes.Where(static change => change.IsDeletion));
            writer.WriteEndObject();
            writer.WriteEndObject();
            writer.WriteEndObject();
        });
    }

    private static void WriteFileChanges(Utf8JsonWriter writer, List<(string Path, byte[] Content)> additions, IEnumerable<FileChange> deletions)
    {
        writer.WriteStartObject("fileChanges");
        writer.WriteStartArray("additions");
        foreach (var (path, content) in additions)
        {
            writer.WriteStartObject();
            writer.WriteString("path", path);
            writer.WriteBase64String("contents", content);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("deletions");
        foreach (var deletion in deletions)
        {
            writer.WriteStartObject();
            writer.WriteString("path", deletion.Path);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
