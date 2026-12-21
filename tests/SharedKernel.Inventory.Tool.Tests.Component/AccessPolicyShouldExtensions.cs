namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on the exit code and transcript of an <c>access-policy</c> command.</summary>
internal static class AccessPolicyShouldExtensions
{
    /// <summary>Verifies that the command rejected its input with exit code 2 and said why.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="message">Text that the transcript must contain, compared ordinally.</param>
    public static void ShouldRejectInput(this (int ExitCode, string Output) result, string message)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(message, StringComparison.Ordinal);
    }
}
