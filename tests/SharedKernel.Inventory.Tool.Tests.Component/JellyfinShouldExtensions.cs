namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on the exit code and transcript of a <c>jellyfin</c> command.</summary>
internal static class JellyfinShouldExtensions
{
    /// <summary>Verifies that the command exited with code 2 because the server refused the declared administrator credential.</summary>
    /// <param name="result">The exit code and complete transcript.</param>
    public static void ShouldReportRefusedAdministrator(this (int ExitCode, string Output) result)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("refused the declared administrator credential", StringComparison.Ordinal);
    }
}
