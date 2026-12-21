using System.CommandLine;
using System.Globalization;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>
/// Proves that every fractional option reads a number the same way whatever the machine's culture. System.CommandLine's own
/// parser follows the current culture and accepts thousands separators, so <c>--timeout 2,5</c> became 25 seconds everywhere,
/// <c>2.5</c> became 25 in German, and <c>Infinity</c> did not parse outside the invariant culture.
/// </summary>
public sealed class NumberOptionCultureTests
{
    [Fact]
    public void The_tool_has_fractional_options_to_check()
    {
        // Act, Assert
        FractionalOptions.All().ShouldNotBeEmpty();
    }

    [Theory]
    [MemberData(nameof(FractionalOptions.PathsInCultures), MemberType = typeof(FractionalOptions))]
    public void A_point_is_the_decimal_point_and_a_comma_is_refused(string path, string culture)
    {
        // Arrange
        using var scope = new CultureScope(CultureInfo.GetCultureInfo(culture));
        var option = FractionalOptions.All().Where(entry => entry.Path == path).ShouldHaveSingleItem().Option;
        var root = new RootCommand { option };

        var point = root.Parse([option.Name, "2.5"]);
        var comma = root.Parse([option.Name, "2,5"]);
        var grouped = root.Parse([option.Name, "1,000"]);

        // Act
        var exponent = root.Parse([option.Name, "1e1"]);

        // Assert
        point.Errors.ShouldBeEmpty();
        FractionalOptions.Read(point, option).ShouldBe(2.5);
        comma.Errors.ShouldNotBeEmpty();
        grouped.Errors.ShouldNotBeEmpty();
        exponent.Errors.ShouldBeEmpty();
        FractionalOptions.Read(exponent, option).ShouldBe(10);
    }

    [Theory]
    [MemberData(nameof(FractionalOptions.PathsInCultures), MemberType = typeof(FractionalOptions))]
    public void Infinity_parses_in_every_culture_so_that_the_command_itself_refuses_it(string path, string culture)
    {
        // Arrange
        using var scope = new CultureScope(CultureInfo.GetCultureInfo(culture));
        var option = FractionalOptions.All().Where(entry => entry.Path == path).ShouldHaveSingleItem().Option;

        // Act
        var result = new RootCommand { option }.Parse([option.Name, "Infinity"]);

        // Assert
        result.Errors.ShouldBeEmpty();
        double.IsPositiveInfinity(FractionalOptions.Read(result, option)).ShouldBeTrue();
    }
}
