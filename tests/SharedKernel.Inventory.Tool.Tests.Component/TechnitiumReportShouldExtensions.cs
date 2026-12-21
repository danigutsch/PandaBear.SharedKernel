using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on the outcome of a <c>technitium</c> or recovery command that reports in JSON.</summary>
internal static class TechnitiumReportShouldExtensions
{
    /// <summary>Verifies that the command refused with exit code 2 and named the reason on standard error.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="reason">Text that standard error must contain, compared ordinally.</param>
    public static void ShouldRefuse(this (int Exit, JsonObject? Report, string Error) result, string reason)
    {
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain(reason, StringComparison.Ordinal);
    }
}
