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
    [InlineData("var n = (await LoadItemAsync()).Length;", "var item = await LoadItemAsync();", "var n = item.Length;")]
    [InlineData("var n = (await GetNamespace()).Length;", "var result = await GetNamespace();", "var n = result.Length;")]
    [InlineData("var n = (await GetAsync()).Length;", "var result = await GetAsync();", "var n = result.Length;")]
    [InlineData("var n = (await Reads()).Length;", "var result = await Reads();", "var n = result.Length;")]
    [InlineData("var n = (await this.ReadSigners(\"a\")).Length;", "var signers = await this.ReadSigners(\"a\");", "var n = signers.Length;")]
    [InlineData("var n = (await Item).Length;", "var result = await Item;", "var n = result.Length;")]
    [InlineData("var n = (await new System.Func<System.Threading.Tasks.Task<string>>(Read)()).Length;", "var result = await new System.Func<System.Threading.Tasks.Task<string>>(Read)();", "var n = result.Length;")]
    [InlineData("var n = (await Read())?.Length;", "var result = await Read();", "var n = result?.Length;")]
    [InlineData("var n = (await Read())[0];", "var result = await Read();", "var n = result[0];")]
    [InlineData("string s;\n        s = (await Read()).Trim();", "var result = await Read();", "s = result.Trim();")]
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
    [InlineData("if (Flag) { var n = (await Read()).Length; }")]
    [InlineData("var n = Flag switch { true => (await Read()).Length, _ => 0 };")]
    [InlineData("async System.Threading.Tasks.Task<int> Local() => (await Read()).Length;")]
    public async Task No_fix_is_offered_where_naming_the_result_would_change_when_it_is_awaited(string statements)
    {
        // Act
        var actions = await AwaitMemberAccessFixScenario.GetActions(statements);

        // Assert
        actions.ShouldBeEmpty();
    }
}
