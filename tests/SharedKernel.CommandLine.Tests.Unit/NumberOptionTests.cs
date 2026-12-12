using System.Globalization;
using SharedKernel.Testing;

namespace SharedKernel.CommandLine.Tests.Unit;

/// <summary>Tests the culture-invariant number option.</summary>
public sealed class NumberOptionTests
{
    [Theory]
    [InlineData("", "2.5", 2.5)]
    [InlineData("de-DE", "2.5", 2.5)]
    [InlineData("fr-FR", "2.5", 2.5)]
    [InlineData("en-US", "-0.25", -0.25)]
    [InlineData("de-DE", "1e3", 1000)]
    [InlineData("de-DE", " 7 ", 7)]
    [InlineData("de-DE", "+4", 4)]
    public void A_number_reads_the_same_in_every_culture(string culture, string token, double expected)
    {
        // Arrange
        using var scope = new CultureScope(CultureInfo.GetCultureInfo(culture));
        var option = new NumberOption<double>("--timeout", "Deadline.");

        // Act
        var result = CommandParsing.Parse([option], "--timeout", token);

        // Assert
        result.Errors.ShouldBeEmpty();
        result.GetValue(option).ShouldBe(expected);
    }

    [Theory]
    [InlineData("", "2,5")]
    [InlineData("de-DE", "2,5")]
    [InlineData("en-US", "1,000")]
    [InlineData("de-DE", "1.000,5")]
    [InlineData("de-DE", "")]
    [InlineData("de-DE", "abc")]
    [InlineData("de-DE", "∞")]
    [InlineData("de-DE", "0x10")]
    public void A_comma_a_thousands_separator_or_anything_else_is_a_parse_error(string culture, string token)
    {
        // Arrange
        using var scope = new CultureScope(CultureInfo.GetCultureInfo(culture));
        var option = new NumberOption<double>("--timeout", "Deadline.");

        // Act
        var result = CommandParsing.Parse([option], "--timeout", token);

        // Assert
        CommandParsing.Errors(result).ShouldBe([option.InvalidMessage]);
    }

    [Theory]
    [InlineData("de-DE", "Infinity", double.PositiveInfinity)]
    [InlineData("en-US", "-Infinity", double.NegativeInfinity)]
    [InlineData("de-DE", "1e400", double.PositiveInfinity)]
    public void Infinity_parses_in_every_culture_so_that_the_command_decides(string culture, string token, double expected)
    {
        // Arrange
        using var scope = new CultureScope(CultureInfo.GetCultureInfo(culture));
        var option = new NumberOption<double>("--timeout", "Deadline.");

        // Act
        var result = CommandParsing.Parse([option], "--timeout", token);

        // Assert
        result.Errors.ShouldBeEmpty();
        result.GetValue(option).ShouldBe(expected);
    }

    [Fact]
    public void Not_a_number_parses_in_every_culture_so_that_the_command_decides()
    {
        // Arrange
        using var scope = new CultureScope(CultureInfo.GetCultureInfo("de-DE"));
        var option = new NumberOption<double>("--timeout", "Deadline.");

        // Act
        var result = CommandParsing.Parse([option], "--timeout", "NaN");

        // Assert
        result.Errors.ShouldBeEmpty();
        double.IsNaN(result.GetValue(option)).ShouldBeTrue();
    }

    [Theory]
    [InlineData("de-DE", "12.5", 12.5)]
    [InlineData("", "100", 100)]
    public void A_decimal_reads_the_same_in_every_culture(string culture, string token, double expected)
    {
        // Arrange
        using var scope = new CultureScope(CultureInfo.GetCultureInfo(culture));
        var option = new NumberOption<decimal>("--percent", "Percent.");

        // Act
        var result = CommandParsing.Parse([option], "--percent", token);

        // Assert
        result.Errors.ShouldBeEmpty();
        result.GetValue(option).ShouldBe((decimal)expected);
    }

    [Fact]
    public void A_decimal_with_a_thousands_separator_is_a_parse_error()
    {
        // Arrange
        var option = new NumberOption<decimal>("--percent", "Percent.");

        // Act
        var result = CommandParsing.Parse([option], "--percent", "1,000");

        // Assert
        CommandParsing.Errors(result).ShouldBe(["--percent requires a number with an optional '.' decimal point and no thousands separator, such as 2.5."]);
    }

    [Fact]
    public void The_description_and_the_default_are_kept()
    {
        // Arrange
        var option = new NumberOption<double>("--timeout", "Deadline in seconds.") { DefaultValueFactory = static _ => 30 };

        // Act
        var result = CommandParsing.Parse([option]);

        // Assert
        option.Description.ShouldBe("Deadline in seconds.");
        result.GetValue(option).ShouldBe(30);
    }

    [Fact]
    public void A_null_description_is_refused()
    {
        // Arrange
        Action construct = static () => _ = new NumberOption<double>("--timeout", null!);

        // Act and assert
        construct.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("description");
    }
}
