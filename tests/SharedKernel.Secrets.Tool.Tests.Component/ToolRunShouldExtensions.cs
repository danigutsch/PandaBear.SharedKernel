namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Asserts on a <see cref="ToolRun"/> with the shared command assertions.</summary>
internal static class ToolRunShouldExtensions
{
    /// <summary>Verifies that the run exited with code 0.</summary>
    public static void ShouldSucceed(this ToolRun run) => run.AsCommandRun().ShouldSucceed();

    /// <summary>Verifies that the run exited with <paramref name="exitCode"/> and that standard error contains <paramref name="error"/>.</summary>
    public static void ShouldFail(this ToolRun run, int exitCode, string error) => run.AsCommandRun().ShouldFail(exitCode, error);

    private static CommandRun AsCommandRun(this ToolRun run) => new(run.ExitCode, run.Output, run.Error);
}
