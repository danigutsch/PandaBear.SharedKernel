namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Verifies code fixes preserve existing local names and decline stale diagnostic spans.</summary>
public sealed class ResultProjectionCodeFixBoundaryTests
{
    private const string Source = """
        using SharedKernel.Results;

        public static class Example
        {
            public static Result<int> Build(bool accepted, int mappedValue, int mappedValue2)
            {
                var input = accepted ? Result.Ok(2) : Result.Conflict<int>("source");
                if (input.IsFailure)
                    return input.ConvertError<int, int>();
                return Result.Ok(input.Value + mappedValue + mappedValue2);
            }
        }
        """;

    [Fact]
    public async Task Projection_chooses_a_fresh_parameter_after_two_existing_names()
    {
        // Arrange
        var scenario = await ResultProjectionScenario.AtMarker(Source, "if (input.IsFailure)");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.Text.ShouldContain("mappedValue3 => mappedValue3 + mappedValue + mappedValue2", StringComparison.Ordinal);
        fix.ShouldCompileWithoutWarnings();
    }

    [Theory]
    [InlineData("input.IsFailure")]
    [InlineData("return Result.Ok(input.Value")]
    public async Task Stale_diagnostics_at_other_spans_do_not_offer_a_rewrite(string spanText)
    {
        // Arrange
        var scenario = await ResultProjectionScenario.AtMarker(Source, spanText);

        // Act
        var actions = await scenario.OfferFixes();

        // Assert
        actions.ShouldBeEmpty();
    }
}
