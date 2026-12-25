namespace SharedKernel.Packages.Tests.Unit;

/// <summary>States expectations on external asset plans and reports.</summary>
internal static class ExternalAssetShouldExtensions
{
    /// <summary>Checks that exactly the targets are pending and that each of them can be installed.</summary>
    public static void ShouldBePending(this ExternalAssetPlan plan, params string[] targets) =>
        plan.Pending.Select(static asset => asset.Problem is null ? asset.Target : $"{asset.Target}: {asset.Problem}").ToArray().ShouldBe(targets);

    /// <summary>Checks that every pending asset was installed and the plan made afterwards is empty.</summary>
    public static void ShouldHaveInstalled(this ExternalAssetReport report, params string[] targets)
    {
        report.Outcomes.Select(static outcome => outcome.Installed ? outcome.Asset.Target : $"{outcome.Asset.Target}: {outcome.Detail}").ToArray().ShouldBe(targets);
        report.Remaining.Pending.ShouldBeEmpty("The plan after the installation must be empty.");
        report.IsComplete.ShouldBeTrue();
    }

    /// <summary>Checks that the only pending asset failed for a reason that holds <paramref name="detail"/> and is still pending.</summary>
    public static void ShouldHaveFailed(this ExternalAssetReport report, string detail)
    {
        var outcome = report.Outcomes.ShouldHaveSingleItem();
        outcome.Installed.ShouldBeFalse();
        outcome.Detail.ShouldContain(detail, StringComparison.Ordinal);
        report.Remaining.Pending.ShouldHaveSingleItem().Target.ShouldBe(outcome.Asset.Target);
        report.IsComplete.ShouldBeFalse();
    }
}
