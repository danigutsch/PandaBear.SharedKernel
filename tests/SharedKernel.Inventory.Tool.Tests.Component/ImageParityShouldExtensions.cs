namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Names the outcomes that several image parity tests expect.</summary>
internal static class ImageParityShouldExtensions
{
    /// <summary>Asserts that the check exited 1 with a finding against the <c>app/web</c> service.</summary>
    /// <param name="result">The exit code and transcript of the command.</param>
    /// <param name="finding">The text that follows the service name.</param>
    public static void ShouldFailTheWebService(this (int ExitCode, string Output) result, string finding)
    {
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL app/web: {finding}", StringComparison.Ordinal);
    }
}
