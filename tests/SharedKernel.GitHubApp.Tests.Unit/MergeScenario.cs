namespace SharedKernel.GitHubApp.Tests.Unit;

/// <summary>A fake GitHub with the branches <c>upper</c> and <c>lower</c>, and a merge of <c>lower</c> into <c>upper</c>.</summary>
internal sealed class MergeScenario
{
    /// <summary>The tip of <c>upper</c>.</summary>
    public const string UpperTip = "a000000000000000000000000000000000000000";

    /// <summary>The tip of <c>lower</c>.</summary>
    public const string LowerTip = "d000000000000000000000000000000000000000";

    /// <summary>Gets the fake GitHub.</summary>
    public FakeGitHub GitHub { get; } = new() { Heads = { ["upper"] = UpperTip, ["lower"] = LowerTip } };

    /// <summary>Merges <paramref name="from"/> into <c>upper</c> with the tips that the caller read.</summary>
    public async Task<MergedCommit?> Merge(string from = "lower", string branchTip = UpperTip, string fromTip = LowerTip)
    {
        using var client = GitHub.CreateClient();
        return await new BranchMerger(client, FakeGitHub.Secret, BranchTarget.Create("o/r", "upper")).Merge(from, branchTip, fromTip, TestContext.Current.CancellationToken).ConfigureAwait(false);
    }
}
