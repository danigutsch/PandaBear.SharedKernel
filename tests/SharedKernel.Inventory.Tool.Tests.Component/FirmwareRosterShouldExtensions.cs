namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Names the outcome that several firmware roster tests expect.</summary>
internal static class FirmwareRosterShouldExtensions
{
    /// <summary>Asserts that the command exited 2 and wrote no report.</summary>
    /// <param name="run">The recorded outcome.</param>
    public static void ShouldBeRefusedWithoutAReport(this ScreenedRun run)
    {
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldBeEmpty();
    }
}
