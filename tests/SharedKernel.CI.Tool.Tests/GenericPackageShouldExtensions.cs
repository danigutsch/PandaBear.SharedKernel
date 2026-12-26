namespace SharedKernel.CI.Tool.Tests;

/// <summary>Assertions on the runs of <c>upload-generic-package</c>.</summary>
internal static class GenericPackageShouldExtensions
{
    /// <summary>Verifies that the run failed with exactly <paramref name="expectedError"/> and that nothing it wrote holds the token.</summary>
    public static void ShouldFailWithoutTheToken(this CommandRun run, string expectedError)
    {
        run.ShouldFail(2, expectedError);
        run.Error.ShouldBe(expectedError + "\n", "The error is this one line.");
        run.Output.ShouldBeEmpty("A failed upload prints no address to pin.");
        run.Error.ShouldNotContain(GenericPackageScenario.Token, "The token is never written.");
    }
}
