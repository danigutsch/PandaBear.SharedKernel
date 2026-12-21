namespace SharedKernel.Aspire.CodeFixes.Tests.Unit;

/// <summary>Assertions on the result of an Aspire code fix.</summary>
internal static class AppliedFixShouldExtensions
{
    /// <summary>Asserts that the call takes the placeholder as an identifier, not a string, so the source does not compile.</summary>
    /// <param name="fix">The applied fix.</param>
    /// <param name="method">The inserted method.</param>
    /// <param name="placeholder">The placeholder argument.</param>
    public static void ShouldInsertUncompilablePlaceholder(this AppliedFix fix, string method, string placeholder)
    {
        fix.UpdatedText.ShouldContain($"{method}({placeholder})", StringComparison.Ordinal);
        fix.UpdatedText.ShouldNotContain($"{method}(\"{placeholder}\")", StringComparison.Ordinal);
    }
}
