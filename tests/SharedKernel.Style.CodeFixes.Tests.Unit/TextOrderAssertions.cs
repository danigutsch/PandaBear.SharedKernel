namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Assertions on the order of declarations in changed source text.</summary>
internal static class TextOrderAssertions
{
    /// <summary>Verifies that the text contains every declaration and that their first occurrences appear in the given order.</summary>
    /// <param name="text">The source text.</param>
    /// <param name="declarations">The declarations, in the expected order.</param>
    public static void ShouldDeclareInOrder(this string text, params string[] declarations)
    {
        var previous = -1;
        foreach (var declaration in declarations)
        {
            text.ShouldContain(declaration, StringComparison.Ordinal);
            var index = text.IndexOf(declaration, StringComparison.Ordinal);
            var followsPrevious = index > previous;
            followsPrevious.ShouldBeTrue($"'{declaration}' should follow the declaration before it.");
            previous = index;
        }
    }
}
