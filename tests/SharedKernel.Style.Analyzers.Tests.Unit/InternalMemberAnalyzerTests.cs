using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Tests for the SKSTYLE032 rule that declares the members of internal types public.</summary>
public sealed class InternalMemberAnalyzerTests
{
    [Theory]
    [InlineData("internal class C { internal void M() { } }")]
    [InlineData("class C { internal int P { get; set; } }")]
    [InlineData("internal struct C { internal const int Value = 1; }")]
    [InlineData("internal class C { internal static readonly int First = 1, Second = 2; }")]
    [InlineData("internal class C { internal C() { } }")]
    [InlineData("internal class C { internal event System.Action? Changed; }")]
    [InlineData("internal class C { internal int this[int i] => i; }")]
    [InlineData("internal class C { public int P { get; internal set; } }")]
    [InlineData("internal class C { public class Nested { internal void M() { } } }")]
    [InlineData("public class C { private class Nested { internal void M() { } } }")]
    [InlineData("file class C { internal void M() { } }")]
    [InlineData("internal record C { internal void M() { } }")]
    public async Task Internal_member_of_a_type_hidden_from_other_assemblies_is_reported(string source)
    {
        // Act
        var diagnostics = await InternalMemberScenario.Analyze(source);

        // Assert
        diagnostics.ShouldHaveSingleItem().Severity.ShouldBe(DiagnosticSeverity.Warning);
    }

    [Theory]
    [InlineData("public class C { internal void M() { } }")]
    [InlineData("public class C { public int P { get; internal set; } }")]
    [InlineData("public class C { protected class Nested { internal void M() { } } }")]
    [InlineData("internal class C { public void M() { } private void N() { } }")]
    [InlineData("internal class C { protected internal void M() { } private protected void N() { } }")]
    [InlineData("internal class B { protected internal virtual void M() { } } internal class C : B { protected internal override void M() { } }")]
    [InlineData("internal class C { public int P { get; private set; } }")]
    [InlineData("internal class C { internal class Nested { } }")]
    public async Task Other_declarations_are_not_reported(string source)
    {
        // Act
        var diagnostics = await InternalMemberScenario.Analyze(source);

        // Assert
        diagnostics.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_override_of_an_internal_member_is_not_reported()
    {
        // Arrange
        const string source = """
            internal abstract class B { internal abstract void M(); }
            internal class C : B { internal override void M() { } }
            """;

        // Act
        var diagnostics = await InternalMemberScenario.Analyze(source);

        // Assert
        var location = diagnostics.ShouldHaveSingleItem().Location;
        var text = await location.SourceTree!.GetTextAsync(TestContext.Current.CancellationToken);
        var line = text.Lines.GetLineFromPosition(location.SourceSpan.Start).ToString();
        line.ShouldStartWith("internal abstract class B", StringComparison.Ordinal);
    }
}
