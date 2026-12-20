namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests for the SKSTYLE032 code fix that declares a member of an internal type public.</summary>
public sealed class InternalMemberCodeFixTests
{
    [Theory]
    [InlineData("internal void M() { }", "public void M() { }")]
    [InlineData("internal static readonly int Value = 1;", "public static readonly int Value = 1;")]
    [InlineData("internal C() { }", "public C() { }")]
    [InlineData("static internal void M() { }", "static public void M() { }")]
    [InlineData("public int P { get; internal set; }", "public int P { get; set; }")]
    public async Task The_member_becomes_public(string member, string expected)
    {
        // Act
        var text = await InternalMemberFixScenario.Fix(member);

        // Assert
        text.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("internal virtual void M() { }")]
    [InlineData("internal void Extra() { }", "public interface IExtra { void Extra() { } }")]
    public async Task No_fix_is_offered_where_becoming_public_changes_more_than_access(string member, string contract = "")
    {
        // Act
        var actions = await InternalMemberFixScenario.GetActions(member, contract);

        // Assert
        actions.ShouldBeEmpty();
    }
}
