namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>Publishes one commit to <c>feature/x</c> of <c>o/r</c> against a fake that fails it.</summary>
internal static class FirstCommitFailure
{
    /// <summary>Publishes the commit and returns the failure.</summary>
    public static async Task<PublishFailedException> Publish(FakeGitHub github)
    {
        using var client = github.CreateClient();
        PlannedCommit[] commits = [new("l1", "feat: one", null, [new FileChange("a.txt", "blob")])];
        var publisher = new BranchPublisher(client, FakeGitHub.Secret, BranchTarget.Create("o/r", "feature/x"));
        Func<Task> publish = async () => await publisher.Publish(FakeGitHub.BaseOid, commits, (_, _) => Task.FromResult(new byte[] { 1 }), TestContext.Current.CancellationToken);
        return await publish.ShouldThrow<PublishFailedException>();
    }
}
