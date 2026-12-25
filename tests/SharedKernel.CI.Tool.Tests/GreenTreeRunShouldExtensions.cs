namespace SharedKernel.CI.Tool.Tests;

/// <summary>Assertions on the answer of <c>ci find-green-tree</c>.</summary>
internal static class GreenTreeRunShouldExtensions
{
    /// <summary>Verifies that the run succeeded and answered, on standard output and in the step outputs, that the job can be skipped for <paramref name="reason"/>.</summary>
    public static void ShouldSkip(this GreenTreeRun run, string reason) => run.ShouldAnswer("skip", "true", reason);

    /// <summary>Verifies that the run succeeded and answered, on standard output and in the step outputs, that the job must run for <paramref name="reason"/>.</summary>
    public static void ShouldRunTheJob(this GreenTreeRun run, string reason) => run.ShouldAnswer("run", "false", reason);

    private static void ShouldAnswer(this GreenTreeRun run, string verdict, string skip, string reason)
    {
        run.Command.ShouldSucceedQuietly();
        run.Command.Output.ShouldBe($"{verdict}: {reason}\n", "The answer is one line.");
        run.Outputs.ShouldBe($"skip={skip}\nreason={reason}\n");
    }
}
