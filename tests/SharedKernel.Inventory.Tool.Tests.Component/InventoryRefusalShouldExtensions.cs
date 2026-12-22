namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions for a command that refused its input with exit code 2.</summary>
internal static class InventoryRefusalShouldExtensions
{
    /// <summary>Verifies that the command exited with code 2 and wrote nothing to standard output.</summary>
    /// <param name="run">The recorded command outcome.</param>
    public static void ShouldBeRefusedWithoutStandardOutput(this CommandRun run)
    {
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldBe(string.Empty);
    }

    /// <summary>Verifies that the command exited with code 2 and wrote nothing to standard output.</summary>
    /// <param name="run">The screened command outcome.</param>
    public static void ShouldBeRefusedWithoutStandardOutput(this ScreenedRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        run.Recorded().ShouldBeRefusedWithoutStandardOutput();
    }
}
