using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for the SKSTYLE035 rule that names an awaited result before using its members.</summary>
public sealed class AwaitMemberAccessAnalyzerTests
{
    [Theory]
    [InlineData("foreach (var line in (await Read()).Split('\\n')) { }")]
    [InlineData("var length = (await Read()).Length;")]
    [InlineData("var first = (await Read())[0];")]
    [InlineData("var length = (await Find())?.Length;")]
    [InlineData("var length = (await Find())!.Length;")]
    [InlineData("var length = ((await Read())).Length;")]
    [InlineData("var length = ((string)await Load()).Length;")]
    [InlineData("var length = (await Read().ConfigureAwait(false)).Length;")]
    public async Task A_member_of_a_parenthesized_await_is_reported(string statements)
    {
        // Act
        var diagnostics = await AwaitMemberAccessScenario.Analyze(statements);

        // Assert
        diagnostics.ShouldHaveSingleItem().Severity.ShouldBe(DiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData("var text = await Read(); var length = text.Length;")]
    [InlineData("var length = await Read().ContinueWith(t => t.Result.Length);")]
    [InlineData("var text = (await Read());")]
    [InlineData("var text = (string)await Load();")]
    [InlineData("var length = (await Read() + \"b\").Length;")]
    public async Task Other_uses_of_an_await_are_not_reported(string statements)
    {
        // Act
        var diagnostics = await AwaitMemberAccessScenario.Analyze(statements);

        // Assert
        diagnostics.ShouldBeEmpty();
    }
}
