using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Asserts on what the identity commands print and leave behind.</summary>
[UnsupportedOSPlatform("windows")]
internal static class IdentityShouldExtensions
{
    /// <summary>Verifies that neither stream of the run holds any part of a secret key.</summary>
    public static void ShouldNotShowAKey(this ToolRun run)
    {
        foreach (var text in new[] { run.Output, run.Error, System.Text.Encoding.UTF8.GetString(run.Plaintext) })
        {
            text.ShouldNotContain("AGE-SECRET-KEY-", StringComparison.OrdinalIgnoreCase);
            text.ShouldNotContain("QQQQ", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Verifies that <c>check</c> found the identity wanting for a reason that <paramref name="finding"/> is part of.</summary>
    public static void ShouldHaveFinding(this ToolRun run, string finding)
    {
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain(finding, StringComparison.Ordinal);
        run.ShouldNotShowAKey();
    }

    /// <summary>Verifies that a refused <c>restore</c> left nothing, not even the directory.</summary>
    public static void ShouldHaveNothingWritten(this IdentityScenario scenario) =>
        Directory.EnumerateFileSystemEntries(scenario.Home).ShouldBeEmpty();
}
