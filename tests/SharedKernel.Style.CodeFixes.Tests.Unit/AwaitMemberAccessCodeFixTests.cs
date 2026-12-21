namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests for the SKSTYLE035 code fix that names an awaited result.</summary>
public sealed class AwaitMemberAccessCodeFixTests
{
    [Theory]
    [InlineData(
        "foreach (var line in (await ReadSigners(\"a\").ConfigureAwait(false)).Split('\\n')) { }",
        "var signers = await ReadSigners(\"a\").ConfigureAwait(false);",
        "foreach (var line in signers.Split('\\n')) { }")]
    [InlineData("var length = (await Read()).Length;", "var result = await Read();", "var length = result.Length;")]
    [InlineData("var result = 1;\n        var length = (await Read()).Length;", "var result1 = await Read();", "var length = result1.Length;")]
    [InlineData("if ((await Read()).Length > 0) { }", "var result = await Read();", "if (result.Length > 0) { }")]
    [InlineData("System.Console.WriteLine((await Read()).Length);", "var result = await Read();", "System.Console.WriteLine(result.Length);")]
    public async Task The_awaited_result_is_named_before_the_statement(string statements, string? declaration, string? use)
    {
        // Act
        var actions = await AwaitMemberAccessFixScenario.GetActions(statements);

        // Assert
        if (declaration is null)
        {
            actions.ShouldBeEmpty();
            return;
        }

        var text = await AwaitMemberAccessFixScenario.Fix(statements);
        text.ShouldContain(declaration, StringComparison.Ordinal);
        text.ShouldContain(use!, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("var length = Flag ? (await Read()).Length : 0;")]
    [InlineData("var long_ = Flag && (await Read()).Length > 0;")]
    [InlineData("while ((await Read()).Length > 5) { }")]
    [InlineData("System.Func<System.Threading.Tasks.Task<int>> f = async () => (await Read()).Length;")]
    [InlineData("System.Console.WriteLine(Read().Id + (await Read()).Length);")]
    public async Task No_fix_is_offered_where_naming_the_result_would_change_when_it_is_awaited(string statements)
    {
        // Act
        var actions = await AwaitMemberAccessFixScenario.GetActions(statements);

        // Assert
        actions.ShouldBeEmpty();
    }
}
