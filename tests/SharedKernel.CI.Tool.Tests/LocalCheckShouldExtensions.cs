namespace SharedKernel.CI.Tool.Tests;

/// <summary>Assertions on what <c>local-check</c> reported and started.</summary>
internal static class LocalCheckShouldExtensions
{
    /// <summary>Verifies that the report line of <paramref name="lane"/> contains each of <paramref name="expected"/>.</summary>
    public static void ShouldReportLane(this CommandRun run, string lane, params string[] expected)
    {
        var line = LocalCheckReport.Lane(run.Output, lane);
        foreach (var text in expected)
        {
            line.ShouldContain(text, StringComparison.Ordinal);
        }
    }

}
