namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions for the outcome of the Syncthing restore verification.</summary>
internal static class SyncthingRestoreShouldExtensions
{
    /// <summary>Verifies that the command refused with exit code 1, wrote nothing to standard output, and printed the redacted diagnostic.</summary>
    /// <param name="run">The recorded command outcome.</param>
    public static void ShouldBeRefusedWithRedactedDiagnostic(this CommandRun run)
    {
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBeEmpty();
        run.Error.Trim().ShouldBe("The restored Syncthing files do not establish the declared device and folders.");
    }

    /// <summary>Verifies that the command refused with exit code 1, wrote nothing to standard output, and printed the redacted diagnostic.</summary>
    /// <param name="run">The screened command outcome.</param>
    public static void ShouldBeRefusedWithRedactedDiagnostic(this ScreenedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Recorded().ShouldBeRefusedWithRedactedDiagnostic();
    }
}
