extern alias styleanalyzers;

using Microsoft.CodeAnalysis;
using StyleAnalyzer = styleanalyzers::SharedKernel.Style.Analyzers.StyleAnalyzer;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests the SKSTYLE027 code fix, which declares a dynamic local with the static type of its initializer when the calls keep their overload.</summary>
public sealed class StaticTypeForDynamicCodeFixTests
{
    private const string DiagnosticId = "SKSTYLE027";

    [Theory]
    [InlineData("dynamic count = 1; Write(count);", "int count = 1; Write(count);")]
    [InlineData("dynamic count = 1; count = 2; Write(count);", "int count = 1; count = 2; Write(count);")]
    [InlineData("dynamic name = \"tour\"; Write(name);", "string name = \"tour\"; Write(name);")]
    [InlineData("dynamic name = \"tour\"; Single(name);", "string name = \"tour\"; Single(name);")]
    [InlineData("dynamic item = Create(); Single(item);", "Item item = Create(); Single(item);")]
    [InlineData("dynamic count = 1; var box = new Box(count);", "int count = 1; var box = new Box(count);")]
    [InlineData("dynamic count = 1; int doubled = Twice(count);", "int count = 1; int doubled = Twice(count);")]
    [InlineData("dynamic count = 1; await Wait(count);", "int count = 1; await Wait(count);")]
    public async Task Fix_declares_the_static_type_when_every_call_keeps_its_overload(string statements, string expected)
    {
        // Arrange
        var workspace = StaticTypeForDynamicScenario.Create(statements);

        // Act
        var actions = await StaticTypeForDynamicScenario.Actions(workspace);
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem());
        var changed = await workspace.GetDocumentText();
        var compilationDiagnostics = await workspace.GetCompilationDiagnostics();
        var errors = compilationDiagnostics.Where(static item => item.Severity == DiagnosticSeverity.Error);
        var remaining = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer());

        // Assert
        changed.ShouldContain(expected, StringComparison.Ordinal);
        errors.ShouldBeEmpty();
        remaining.ShouldHaveSingleItem(static item => item.Id == DiagnosticId).Location.SourceSpan.Start.ShouldBeGreaterThan(changed.IndexOf("Increment", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("dynamic item = Base(); Write(item);", "the run-time type can pick another overload")]
    [InlineData("dynamic name = Name(); Write(name);", "a sealed value that can be null can pick another overload")]
    [InlineData("dynamic count = 1; Console.WriteLine(count.ToString());", "a member access is not an argument")]
    [InlineData("dynamic count = 1; var result = Twice(count);", "the result would change from dynamic to int")]
    [InlineData("dynamic count = 1; count = \"text\"; Write(count);", "a value of another type is assigned")]
    [InlineData("dynamic count = 1; Increment(ref count);", "a reference argument")]
    [InlineData("dynamic value = null; Write(value);", "the initializer has no type")]
    [InlineData("dynamic shape = new { Id = 1 }; Write(shape);", "an anonymous type cannot be named")]
    [InlineData("dynamic text = Name(); string copy = Upper(text);", "the static call does not compile")]
    public async Task Fix_is_not_offered_when_the_static_type_could_change_behavior(string statements, string reason)
    {
        // Arrange
        var workspace = StaticTypeForDynamicScenario.Create(statements);

        // Act
        var actions = await StaticTypeForDynamicScenario.Actions(workspace);

        // Assert
        actions.ShouldBeEmpty(reason);
    }

    [Fact]
    public async Task Fix_is_not_offered_for_a_parameter_or_member()
    {
        // Arrange
        var workspace = CodeFixWorkspace.Create("public sealed class Consumer { public dynamic Value { get; } = 1; }");

        // Act
        var actions = await StaticTypeForDynamicScenario.Actions(workspace);

        // Assert
        actions.ShouldBeEmpty();
    }
}
