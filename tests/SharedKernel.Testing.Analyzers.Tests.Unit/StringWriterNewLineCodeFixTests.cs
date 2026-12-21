extern alias testingcodefixes;


namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Tests the SKTEST022 code fix that replaces a platform line ending StringWriter with InvariantStringWriter.</summary>
public sealed class StringWriterNewLineCodeFixTests
{
    private const string DiagnosticId = TestingDiagnosticIds.StringWriterNewLine;

    [Theory]
    [InlineData("new StringWriter()", "new InvariantStringWriter()")]
    [InlineData("new StringWriter(CultureInfo.InvariantCulture)", "new InvariantStringWriter()")]
    [InlineData("new StringWriter(System.Globalization.CultureInfo.InvariantCulture)", "new InvariantStringWriter()")]
    public async Task A_string_writer_becomes_an_invariant_string_writer(string creation, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(creation);
        var source = StringWriterNewLineTestSource.Create(creation);
        var scenario = await TestingCodeFixScenario.Reported(source, DiagnosticId, creation);

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.UpdatedText.ShouldContain($"TextWriter writer = {expected};", StringComparison.Ordinal);
        fix.UpdatedText.ShouldContain("using SharedKernel.Testing;", StringComparison.Ordinal);
        fix.ShouldCompileWithoutErrors();
        await fix.ShouldNoLongerReport(DiagnosticId);
    }

    [Fact]
    public async Task A_target_typed_string_writer_becomes_an_invariant_string_writer()
    {
        // Arrange
        const string source = """
            namespace Demo
            {
                public sealed class Capture
                {
                    public StringWriter Output { get; } = new();
                }
            }
            """;
        var scenario = await TestingCodeFixScenario.Reported(source, DiagnosticId, "new()");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.UpdatedText.ShouldContain("public StringWriter Output { get; } = new InvariantStringWriter();", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("new StringWriter(builder)")]
    [InlineData("new StringWriter(builder, CultureInfo.InvariantCulture)")]
    [InlineData("new StringWriter(CultureInfo.CurrentCulture)")]
    public async Task A_writer_over_a_builder_or_with_another_culture_is_not_rewritten(string creation)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(creation);
        var source = StringWriterNewLineTestSource.Create(creation);
        var scenario = await TestingCodeFixScenario.Reported(source, DiagnosticId, creation);

        // Act
        var actions = await scenario.GetCodeActions();

        // Assert
        actions.ShouldBeEmpty();
    }
}
