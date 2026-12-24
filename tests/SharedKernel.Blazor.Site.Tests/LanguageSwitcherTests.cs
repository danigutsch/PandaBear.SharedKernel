using static SharedKernel.Blazor.Site.Tests.SiteFixtures;

namespace SharedKernel.Blazor.Site.Tests;

/// <summary>Tests the language switcher.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class LanguageSwitcherTests : BunitContext
{
    private static readonly LanguageLink[] Languages =
    [
        new(Culture("pt-br"), "Portugues", Link("/pt/tours"), IsCurrent: true),
        new(Culture("en"), "English", Link("/en/tours")),
    ];

    [Fact]
    public void Switcher_is_a_labelled_navigation_with_one_link_per_language_carrying_the_canonical_hreflang_and_lang()
    {
        // Act
        var cut = Render<LanguageSwitcher>(parameters => parameters
            .Add(component => component.Label, "Language")
            .Add(component => component.Languages, Languages));

        // Assert
        cut.Find("nav").GetAttribute("aria-label").ShouldBe("Language");
        var links = cut.FindAll("nav ul li a");
        links.Count.ShouldBe(2);
        links[0].GetAttribute("hreflang").ShouldBe("pt-BR");
        links[0].GetAttribute("lang").ShouldBe("pt-BR");
        links[0].GetAttribute("href").ShouldBe("/pt/tours");
        links[0].TextContent.ShouldBe("Portugues");
        links[1].GetAttribute("hreflang").ShouldBe("en");
    }

    [Fact]
    public void Only_the_current_language_is_marked()
    {
        // Act
        var cut = Render<LanguageSwitcher>(parameters => parameters
            .Add(component => component.Label, "Language")
            .Add(component => component.Languages, Languages));

        // Assert
        var current = cut.FindAll("[aria-current]");
        current.Count.ShouldBe(1);
        current[0].GetAttribute("hreflang").ShouldBe("pt-BR");
        current[0].GetAttribute("aria-current").ShouldBe("true");
    }

    [Fact]
    public void A_switcher_that_posts_the_choice_is_a_labelled_form_with_one_submit_button_per_language()
    {
        // Arrange
        LanguageLink[] choices =
        [
            new(Culture("pt-br"), "Portugues", Link("/language/pt?page=%2Ftours%3Fpage%3D2"), IsCurrent: true),
            new(Culture("en"), "English", Link("/language/en?page=%2Ftours%3Fpage%3D2")),
        ];

        // Act
        var cut = Render<LanguageSwitcher>(parameters => parameters
            .Add(component => component.Label, "Language")
            .Add(component => component.Languages, choices)
            .Add(component => component.PostsChoice, true)
            .Add(component => component.Class, "extra")
            .AddUnmatched("data-test", "x"));

        // Assert
        var form = cut.Find("form");
        form.GetAttribute("method").ShouldBe("post");
        form.GetAttribute("aria-label").ShouldBe("Language");
        BunitElementAssertions.HasClass(form.ClassList, "site-language-switcher");
        form.ShouldCarryExtraClassAndAttribute();
        cut.FindAll("nav, a, script").ShouldBeEmpty("a choice is posted, not followed, and needs no script");
        cut.FindAll("form ul li button").Select(button => button.OuterHtml).ShouldBe(
        [
            "<button type=\"submit\" formaction=\"/language/pt?page=%2Ftours%3Fpage%3D2\" lang=\"pt-BR\" aria-current=\"true\">Portugues</button>",
            "<button type=\"submit\" formaction=\"/language/en?page=%2Ftours%3Fpage%3D2\" lang=\"en\">English</button>",
        ]);
    }

    [Fact]
    public void A_missing_culture_is_rejected()
    {
        // Act
        var render = () => Render<LanguageSwitcher>(parameters => parameters
            .Add(component => component.Label, "Language")
            .Add(component => component.Languages, [new LanguageLink(null!, "x", Link("/en"))]));

        // Assert
        render.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void Extra_attributes_and_class_are_passed_to_the_navigation()
    {
        // Act
        var cut = Render<LanguageSwitcher>(parameters => parameters
            .Add(component => component.Label, "Language")
            .Add(component => component.Languages, Languages)
            .Add(component => component.Class, "extra")
            .AddUnmatched("data-test", "x"));

        // Assert
        var nav = cut.Find("nav");
        BunitElementAssertions.HasClass(nav.ClassList, "site-language-switcher");
        nav.ShouldCarryExtraClassAndAttribute();
    }
}
