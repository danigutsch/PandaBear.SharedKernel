namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on the exit code and the findings that a verification command reports in its transcript.</summary>
internal static class VerificationTranscriptShouldExtensions
{
    /// <summary>Verifies that the command failed with exit code 1 and reported each finding.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="findings">Texts that the transcript must contain, each compared ordinally.</param>
    public static void ShouldFailVerificationReporting(this ScreenedRun result, params string[] findings)
    {
        result.ExitCode.ShouldBe(1);
        foreach (var finding in findings)
        {
            result.Output.ShouldContain(finding, StringComparison.Ordinal);
        }
    }

    /// <summary>Verifies that the command could not prove the outcome, with exit code 2, and reported each finding.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="findings">Texts that the transcript must contain, each compared ordinally.</param>
    public static void ShouldBeUnprovenReporting(this ScreenedRun result, params string[] findings)
    {
        result.ExitCode.ShouldBe(2);
        foreach (var finding in findings)
        {
            result.Output.ShouldContain(finding, StringComparison.Ordinal);
        }
    }

    /// <summary>Verifies that the command refused to continue, with exit code 2, and reported each reason.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="reasons">Texts that the transcript must contain, each compared ordinally.</param>
    public static void ShouldBeRefusedReporting(this ScreenedRun result, params string[] reasons)
    {
        result.ExitCode.ShouldBe(2);
        foreach (var reason in reasons)
        {
            result.Output.ShouldContain(reason, StringComparison.Ordinal);
        }
    }
}
