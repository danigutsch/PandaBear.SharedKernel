namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The outcome of one command together with how many writes the server had seen before and after it.</summary>
/// <param name="exitCode">The exit code.</param>
/// <param name="output">The text that the test reads as output.</param>
/// <param name="screening">What was visible to a reader and what must not appear in it.</param>
/// <param name="writesBefore">The writes that the server had seen before the command.</param>
/// <param name="writesAfter">The writes that the server had seen after the command.</param>
/// <param name="applying">Whether the command was allowed to write because it applied the declaration.</param>
internal sealed class WriteCountedRun(int exitCode, string output, Screening screening, int writesBefore, int writesAfter, bool applying)
    : ScreenedRun(exitCode, output, string.Empty, screening)
{
    /// <summary>Asserts that a command that does not apply the declaration left the server's writes unchanged.</summary>
    public void ShouldNotHaveWrittenUnlessApplying()
    {
        if (!applying)
        {
            writesAfter.ShouldBe(writesBefore);
        }
    }
}
