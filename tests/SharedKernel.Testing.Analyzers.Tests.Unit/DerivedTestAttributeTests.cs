namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>
/// Tests that the testing rules treat a method marked with an attribute derived from <c>FactAttribute</c> or
/// <c>TheoryAttribute</c>, such as a named skip condition, as an xUnit test.
/// </summary>
public sealed class DerivedTestAttributeTests
{
    private const string ConditionalAttributes = """
        public sealed class LinuxFactAttribute : FactAttribute
        {
        }

        public sealed class LinuxTheoryAttribute : TheoryAttribute
        {
        }
        """;

    [Theory]
    [InlineData("[LinuxFact]")]
    [InlineData("[LinuxTheory, InlineData(1)]")]
    public async Task A_derived_test_attribute_applies_the_test_naming_rule(string attributes)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(attributes);
        var parameter = attributes.Contains("Theory", StringComparison.Ordinal) ? "int value" : string.Empty;
        var source = $$"""
            {{ConditionalAttributes}}

            public sealed class TourLoaderTests
            {
                {{attributes}}
                public void UsesLocalWarningSuppression({{parameter}})
                {
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldContain(static candidate => candidate.Id == TestingDiagnosticIds.XunitTestMethodNaming);
        diagnostics.ShouldNotContain(static candidate => candidate.Id == TestingDiagnosticIds.XunitTestClassHelperMethod);
    }

    [Fact]
    public async Task A_derived_test_attribute_offers_the_delegate_inlining_suggestion()
    {
        // Arrange
        var source = $$"""
            using SharedKernel.Testing.Assertions;

            {{ConditionalAttributes}}

            public sealed class SampleTests
            {
                [LinuxFact]
                public void Checks_exception()
                {
                    Action action = () => GC.Collect();
                    action.ShouldThrow<InvalidOperationException>();
                }
            }
            """;

        // Act
        var diagnostics = await AnalyzerTestHarness.GetAnalyzerDiagnostics(source);

        // Assert
        diagnostics.ShouldContain(static candidate => candidate.Id == TestingDiagnosticIds.AssertionDelegateInlining);
    }
}
