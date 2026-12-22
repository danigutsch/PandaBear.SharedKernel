namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on the whole transcript of a <c>vaultwarden sync</c> command.</summary>
internal static class VaultwardenTranscriptShouldExtensions
{
    /// <summary>Verifies the exact exit code and transcript, that nothing secret was printed, and that a read verb wrote nothing.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="exitCode">The exit code that the command must return.</param>
    /// <param name="output">The exact transcript that the command must print.</param>
    public static void ShouldPrintExactly(this WriteCountedRun result, int exitCode, string output)
    {
        ArgumentNullException.ThrowIfNull(result);
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(exitCode, result.Output);
        result.Output.ShouldBe(output);
    }
}
