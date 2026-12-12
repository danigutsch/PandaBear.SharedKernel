
using System.Globalization;

namespace SharedKernel.InputNormalization.Tests.Unit;

/// <summary>Unit tests for NumericSanitizer.SanitizePrice rounding to two decimal places.</summary>
public sealed class NumericSanitizerTests
{
    [Fact]
    public void Sanitize_price_rounds_very_small_values()
    {
        // Act
        var result = NumericSanitizer.SanitizePrice(0.001m);

        // Assert
        result.ShouldBe(0.00m);
    }

    [Fact]
    public void Sanitize_price_rounds_very_small_values_up()
    {
        // Act
        var result = NumericSanitizer.SanitizePrice(0.009m);

        // Assert
        result.ShouldBe(0.01m);
    }

    [Fact]
    public void Sanitize_price_handles_banker_rounding_case_positive_even()
    {
        // Act
        var result = NumericSanitizer.SanitizePrice(2.225m);

        // Assert
        result.ShouldBe(2.23m);
    }

    [Fact]
    public void Sanitize_price_handles_banker_rounding_case_positive_odd()
    {
        // Act
        var result = NumericSanitizer.SanitizePrice(2.215m);

        // Assert
        result.ShouldBe(2.22m);
    }

    [Fact]
    public void Sanitize_price_handles_floating_point_precision_issue()
    {
        // Act
        var result = NumericSanitizer.SanitizePrice(0.1m + 0.2m);

        // Assert
        result.ShouldBe(0.30m);
    }

    [Theory]
    [InlineData("10.00", "10.00")]
    [InlineData("10.01", "10.01")]
    [InlineData("10.10", "10.10")]
    [InlineData("10.99", "10.99")]
    [InlineData("10.994", "10.99")]
    [InlineData("10.995", "11.00")]
    [InlineData("10.996", "11.00")]
    [InlineData("1.001", "1.00")]
    [InlineData("1.004", "1.00")]
    [InlineData("1.005", "1.01")]
    [InlineData("1.006", "1.01")]
    [InlineData("1.009", "1.01")]
    public void Sanitize_price_rounds_correctly_for_various_inputs(string input, string expected)
    {
        // Act
        var result = NumericSanitizer.SanitizePrice(decimal.Parse(input, CultureInfo.InvariantCulture));

        // Assert
        result.ShouldBe(decimal.Parse(expected, CultureInfo.InvariantCulture));
    }
}
