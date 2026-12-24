using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests the identification lines of the operator on their own, as a footer shows them.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class OperatorIdentificationTests : BunitContext
{
    [Theory]
    [InlineData("en", "Company number")]
    [InlineData("pt-BR", "Número da empresa")]
    public void The_lines_are_shown_in_the_texts_of_the_UI_culture_without_a_privacy_catalog(string culture, string label)
    {
        // Arrange
        using var ui = new UiCulture(culture);
        var portuguese = Profiles.Small();
        portuguese.Identification[0].Label = "Número da empresa";
        var profile = Profiles.Small();
        profile.Localized["pt"] = portuguese;
        Services.AddSingleton(profile);

        // Act
        var cut = Render<OperatorIdentification>(parameters => parameters.Add(component => component.Class, "footer").AddUnmatched("data-test", "x"));

        // Assert
        var list = cut.Find("dl");
        list.GetAttribute("class").ShouldBe("operator-identification footer");
        list.GetAttribute("data-test").ShouldBe("x");
        list.QuerySelectorAll("div > dt").ShouldHaveSingleItem().TextContent.ShouldBe(label);
        list.QuerySelectorAll("div > dd").ShouldHaveSingleItem().TextContent.ShouldBe("12345");
    }

    [Fact]
    public void An_operator_without_lines_gets_no_list()
    {
        // Arrange
        Services.AddSingleton(new OperatorProfile());

        // Act
        var cut = Render<OperatorIdentification>();

        // Assert
        cut.Markup.Trim().ShouldBeEmpty();
    }

    [Fact]
    public void A_missing_value_shows_the_marker_of_the_privacy_notice()
    {
        // Arrange
        Services.AddSingleton(new OperatorProfile { Identification = { new IdentificationLine { Label = "Company number" } } });

        // Act
        var cut = Render<OperatorIdentification>();

        // Assert
        cut.Find("dd mark").TextContent.ShouldBe("(not configured)");
    }
}
