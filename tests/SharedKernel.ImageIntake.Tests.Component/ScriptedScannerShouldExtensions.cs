namespace SharedKernel.ImageIntake.Tests.Component;

/// <summary>Assertions on how often the intake asked a scanner to scan.</summary>
internal static class ScriptedScannerShouldExtensions
{
    /// <summary>Asserts that the intake never asked the scanner to scan.</summary>
    /// <param name="scanner">The scanner.</param>
    public static void ShouldNotHaveScanned(this ScriptedScanner scanner) => scanner.Calls.ShouldBe(0);

    /// <summary>Asserts that the intake asked the scanner to scan exactly once.</summary>
    /// <param name="scanner">The scanner.</param>
    public static void ShouldHaveScannedOnce(this ScriptedScanner scanner) => scanner.Calls.ShouldBe(1);
}
