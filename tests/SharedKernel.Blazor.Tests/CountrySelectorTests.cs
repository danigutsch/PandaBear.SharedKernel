using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using SharedKernel.BuildingBlocks;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the searchable country selector.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class CountrySelectorTests : BunitContext
{
    /// <summary>Lets focus calls succeed.</summary>
    public CountrySelectorTests() => JSInterop.Mode = JSRuntimeMode.Loose;

    [Fact]
    public void A_closed_selector_shows_the_placeholder_and_no_list()
    {
        // Arrange & Act
        var cut = this.RenderSelector(configure: parameters => parameters.Add(component => component.Id, "country"));

        // Assert
        var button = cut.Find("button#country");
        button.GetAttribute("aria-expanded").ShouldBe("false");
        button.TextContent.ShouldBe("-- Select Country --");
        button.HasAttribute("aria-controls").ShouldBeFalse();
        cut.FindAll(".country-selector__menu").ShouldBeEmpty();
    }

    [Fact]
    public async Task Opening_lists_every_country_by_english_name_and_links_the_button_to_the_list()
    {
        // Arrange
        var cut = this.RenderSelector(configure: parameters => parameters.Add(component => component.Id, "country"));

        // Act
        await cut.Find("button#country").ClickAsync();

        // Assert
        var button = cut.Find("button#country");
        button.GetAttribute("aria-expanded").ShouldBe("true");
        cut.Find(".country-selector__menu").GetAttribute("id").ShouldBe(button.GetAttribute("aria-controls"));
        cut.FindAll(".country-selector__item").Count.ShouldBe(CountryCode.AllByEnglishName.Count);
        cut.FindAll(".country-selector__item")[0].TextContent.ShouldBe(CountryCode.AllByEnglishName[0].EnglishName);
    }

    [Fact]
    public async Task Typing_filters_by_name_or_code()
    {
        // Arrange
        var cut = this.RenderSelector();
        await cut.Find("button").ClickAsync();

        // Act
        await cut.Find(".country-selector__search").InputAsync(new ChangeEventArgs { Value = "brazil" });
        var byName = cut.FindAll(".country-selector__item").Select(item => item.TextContent).ToList();
        await cut.Find(".country-selector__search").InputAsync(new ChangeEventArgs { Value = "br" });
        var byCode = cut.FindAll(".country-selector__item").Select(item => item.TextContent).ToList();

        // Assert
        byName.ShouldBe(["Brazil"]);
        byCode.ShouldContain("Brazil");
    }

    [Fact]
    public async Task Choosing_a_country_binds_its_code_closes_the_list_and_returns_focus()
    {
        // Arrange
        var value = string.Empty;
        var cut = this.RenderSelector(onValueChanged: code => value = code, configure: parameters => parameters.Add(component => component.Id, "country"));
        await cut.Find("button#country").ClickAsync();

        // Act
        await cut.Find(".country-selector__search").InputAsync(new ChangeEventArgs { Value = "brazil" });
        await cut.Find(".country-selector__item").ClickAsync();

        // Assert
        value.ShouldBe("BR");
        cut.FindAll(".country-selector__menu").ShouldBeEmpty();
        JSInterop.VerifyFocusAsyncInvoke(1);
    }

    [Fact]
    public void A_chosen_country_is_named_on_the_button_and_described_by_it()
    {
        // Arrange & Act
        var cut = this.RenderSelector("BR", configure: parameters => parameters.Add(component => component.Id, "country"));

        // Assert
        var button = cut.Find("button#country");
        button.TextContent.ShouldBe("Brazil");
        button.GetAttribute("aria-describedby").ShouldBe("country-selection");
    }

    [Fact]
    public async Task Escape_closes_the_list_and_returns_focus_to_the_button()
    {
        // Arrange
        var cut = this.RenderSelector();
        await cut.Find("button").ClickAsync();

        // Act
        await cut.Find(".country-selector").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" });

        // Assert
        cut.FindAll(".country-selector__menu").ShouldBeEmpty();
        JSInterop.VerifyFocusAsyncInvoke(1);
    }

    [Fact]
    public async Task A_search_without_a_match_says_so_in_the_given_language()
    {
        // Arrange
        var cut = this.RenderSelector(configure: parameters => parameters
            .Add(component => component.Texts, new CountrySelectorTexts { NoResults = "Nenhum pais" }));
        await cut.Find("button").ClickAsync();

        // Act
        await cut.Find(".country-selector__search").InputAsync(new ChangeEventArgs { Value = "zzzz" });

        // Assert
        cut.Find("[role=status]").TextContent.ShouldBe("Nenhum pais");
    }

    [Fact]
    public async Task The_names_the_flags_and_the_offered_countries_come_from_the_caller()
    {
        // Arrange
        var cut = this.RenderSelector(configure: parameters => parameters
            .Add(component => component.Countries, [CountryCode.Restore("BR"), CountryCode.Restore("PT")])
            .Add(component => component.NameOf, code => code.Value == "BR" ? "Brasil" : "Portugal")
            .Add(component => component.Flag, (RenderFragment<CountryCode>)(code => builder => builder.AddContent(0, "flag-" + code.Value))));

        // Act
        await cut.Find("button").ClickAsync();

        // Assert
        cut.FindAll(".country-selector__item").Select(item => item.TextContent).ShouldBe(["flag-BRBrasil", "flag-PTPortugal"]);
        cut.Find(".country-selector__flag").GetAttribute("aria-hidden").ShouldBe("true");
    }
}
