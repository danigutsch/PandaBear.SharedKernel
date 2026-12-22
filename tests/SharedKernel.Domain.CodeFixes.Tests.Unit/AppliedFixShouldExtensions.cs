namespace SharedKernel.Domain.CodeFixes.Tests.Unit;

/// <summary>Assertions on the result of a domain code fix.</summary>
internal static class AppliedFixShouldExtensions
{
    /// <summary>Asserts that the <c>Count</c> property has a private setter and the project still compiles.</summary>
    /// <param name="fix">The applied fix.</param>
    public static void ShouldMakeCountSetterPrivate(this AppliedFix fix)
    {
        fix.UpdatedText.ShouldContain("public int Count { get; private set; }", StringComparison.Ordinal);
        fix.CompilationErrors.ShouldBeEmpty();
    }
}
