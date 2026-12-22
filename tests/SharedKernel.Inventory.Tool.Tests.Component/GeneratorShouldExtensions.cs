namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Names the outcome that several generator tests expect.</summary>
internal static class GeneratorShouldExtensions
{
    /// <summary>Asserts that the command exited 2 and gave the reason on standard error.</summary>
    /// <param name="run">The outcome of the command.</param>
    /// <param name="reason">Text that standard error must contain.</param>
    public static void ShouldRefuse(this GeneratorRun run, string reason)
    {
        run.Exit.ShouldBe(2);
        run.Error.ShouldContain(reason, StringComparison.Ordinal);
    }
}
