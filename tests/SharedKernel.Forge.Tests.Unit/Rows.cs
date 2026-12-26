namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Builds queue rows and the policy that the tests of the planner and the train start from.</summary>
internal static class Rows
{
    /// <summary>Gets a policy that requires up-to-date branches, batches four, waits five minutes and puts fixes first.</summary>
    public static TrainPolicy Policy { get; } = new("origin", "main", "train/candidate-", 4, TimeSpan.FromMinutes(5), ["fix"], MergeStyle.Merge, MergeStyle.FastForwardOnly, RequireUpToDate: true, AcceptBranchless: false);

    /// <summary>A pull request onto the trunk that is green, level and mergeable unless the arguments say otherwise.</summary>
    public static QueuedPullRequest Row(long number, CheckState status = CheckState.Success, int behind = 0, bool mergeable = true, string? title = null, string? head = null, string @base = "main") =>
        new(number, head ?? $"feat/{number}", $"sha{number}", @base, title ?? $"feat: change {number}", string.Empty, status, behind, mergeable);
}
