using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Asserts on what the identity operations report and leave behind.</summary>
[UnsupportedOSPlatform("windows")]
internal static class IdentityFileShouldExtensions
{
    /// <summary>Verifies that the check found the file wanting for a reason that <paramref name="finding"/> is part of, without reading its content.</summary>
    public static void ShouldHaveUnreadFinding(this IdentityFileScenario scenario, CommandRun run, string finding)
    {
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain(finding, StringComparison.Ordinal);
        run.Error.ShouldBeEmpty();
        scenario.Age.Handed.ShouldBeEmpty();
    }

    /// <summary>Verifies that the operation reported no part of a secret key.</summary>
    public static void ShouldNotShowAKey(this CommandRun run)
    {
        var reported = run.Output + run.Error;
        reported.ShouldNotContain("AGE-SECRET-KEY-", StringComparison.OrdinalIgnoreCase);
        reported.ShouldNotContain("QQQQ", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Verifies that the provider was handed <paramref name="count"/> identities and that each buffer is overwritten by now.</summary>
    public static void ShouldHaveErasedIdentities(this IdentityFileScenario scenario, int count)
    {
        scenario.Age.Handed.Count.ShouldBe(count);
        scenario.Age.Handed.ShouldAllSatisfy(static identity => identity.Span.IndexOfAnyExcept((byte)0).ShouldBe(-1));
    }

    /// <summary>Verifies that a refused restore left nothing, not even the directory.</summary>
    public static void ShouldHaveNothingWritten(this IdentityFileScenario scenario) =>
        Directory.EnumerateFileSystemEntries(scenario.Home).ShouldBeEmpty();
}
