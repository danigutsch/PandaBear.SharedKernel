using System.Text;
using System.Text.Json;

namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Publishes one commit to a fake GitHub, where the content of each file is the text of its blob id, and bytes that are no text for <c>binary</c>.</summary>
internal static class SingleCommitPublish
{
    /// <summary>Publishes <paramref name="commit"/> on top of the base commit.</summary>
    public static async Task<IReadOnlyList<PublishedCommit>> Run(FakeGitHub github, PlannedCommit commit)
    {
        using var client = github.CreateClient();
        return await new BranchPublisher(client, FakeGitHub.Secret, BranchTarget.Create("o/r", "feature/x"))
            .Publish(FakeGitHub.BaseOid, [commit], static (blob, _) => Task.FromResult(blob == "binary" ? [0xFF, 0x00] : Encoding.UTF8.GetBytes(blob)), TestContext.Current.CancellationToken);
    }

    /// <summary>Returns the body of the only request that was posted to <paramref name="path"/>.</summary>
    public static JsonDocument Body(FakeGitHub github, string path) =>
        JsonDocument.Parse(github.Calls(HttpMethod.Post, path).ShouldHaveSingleItem().Body!);
}
