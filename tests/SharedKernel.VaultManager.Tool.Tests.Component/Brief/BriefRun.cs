using SharedKernel.Vault.Brief;
using SharedKernel.Vault.Matching;
using SharedKernel.Vault.Merge;
using SharedKernel.Vault.Pipeline;
using SharedKernel.VaultManager.Tool.Tests.Component.Pipeline;

namespace SharedKernel.VaultManager.Tool.Tests.Component.Brief;

/// <summary>Reads, scans, and merges inputs as the merge command does, and builds the brief of the result.</summary>
internal static class BriefRun
{
    /// <summary>Runs the merge pipeline on the inputs and returns the brief built from the result together with the result.</summary>
    public static (BriefDocument Brief, PipelineResult Result) Build(IReadOnlyList<string> inputs, MergeDecisions? decisions = null, MergePolicy? policy = null)
    {
        decisions ??= MergeDecisions.None;
        var pipeline = new TestPrompts("fixture export password").Environment().CreatePipeline();
        ScannedVault scanned = VaultPipeline.Scan(pipeline.Load(inputs, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        PipelineResult result = pipeline.Merge(scanned, new MergeRequest { Policy = policy ?? new MergePolicy(), Decisions = decisions }, TestContext.Current.CancellationToken);
        return (BriefBuilder.Build([.. inputs.Select(Path.GetFileName).OfType<string>()], scanned, result, decisions), result);
    }

    /// <summary>The field of a brief group with the given path; it must be listed exactly once.</summary>
    public static BriefField Field(BriefGroup group, string fieldPath) =>
        group.Fields.ShouldHaveSingleItem(field => string.Equals(field.FieldPath, fieldPath, StringComparison.Ordinal));

    /// <summary>Decisions that link two items, as a user links items with different user names, which do not match on their own.</summary>
    public static MergeDecisions Linked(string first, string second) => new([], new MatchOverrides([new OriginKeyPair(first, second)], []));
}
