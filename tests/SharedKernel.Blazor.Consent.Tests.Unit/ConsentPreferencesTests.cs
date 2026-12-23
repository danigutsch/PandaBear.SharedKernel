using System.Globalization;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests the form that changes or withdraws consent later.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ConsentPreferencesTests : BunitContext
{
    private static readonly ConsentTexts English = ConsentTexts.For(new CultureInfo("en"));

    [Fact]
    public void The_preferences_render_nothing_when_nothing_needs_consent()
    {
        // Arrange
        using var site = ConsentSite.Create();
        site.Install(this);

        // Act
        var cut = Render<ConsentPreferences>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        cut.Markup.ShouldBeEmpty("there is no choice to change");
    }

    [Fact]
    public void The_preferences_show_even_when_no_decision_is_needed_any_more_with_the_granted_categories_checked()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics, Features.Marketing]);
        site.Install(this);

        // Act
        var cut = Render<ConsentPreferences>(parameters => parameters
            .AddCascadingValue(site.Visit(granted: [ConsentCategory.Analytics]))
            .Add(component => component.Texts, English));

        // Assert
        var boxes = cut.FindAll("input[type=checkbox]");
        boxes.Select(box => (box.GetAttribute("value"), box.HasAttribute("checked"))).ShouldBeEquivalentTo(("Analytics", true), ("Marketing", false));
        cut.Find(".consent-preferences__status").TextContent.ShouldBe("You currently allow: Analytics.");
    }

    [Fact]
    public void Without_a_decision_nothing_is_checked_and_the_status_says_so()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentPreferences>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, English));

        // Assert
        cut.Find("input[type=checkbox]").HasAttribute("checked").ShouldBeFalse("nothing was consented to");
        cut.Find(".consent-preferences__status").TextContent.ShouldBe("You currently allow no optional category.");
    }

    [Fact]
    public void Saving_posts_the_choice_and_withdrawing_posts_a_rejection_each_with_the_antiforgery_token()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentPreferences>(parameters => parameters
            .AddCascadingValue(site.Visit("/privacy", pathBase: "/app", granted: [ConsentCategory.Analytics]))
            .Add(component => component.Texts, English));

        // Assert
        cut.Find("form").GetAttribute("method").ShouldBe("post");
        cut.Find("form").GetAttribute("action").ShouldBe("/app/consent/save");
        cut.Find("input[type=hidden][name=__RequestVerificationToken]").GetAttribute("value").ShouldBe("request-token");
        cut.Find("input[name=returnUrl]").GetAttribute("value").ShouldBe("/privacy");
        cut.FindAll("button[formaction]").Select(button => (button.TextContent, button.GetAttribute("formaction")))
            .ShouldBeEquivalentTo(("Save my choices", "/app/consent/save"), ("Withdraw consent", "/app/consent/reject"));
    }

    [Fact]
    public void The_preferences_are_a_labelled_section_in_brazilian_portuguese_when_asked_to()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentPreferences>(parameters => parameters
            .AddCascadingValue(site.Visit())
            .Add(component => component.Texts, ConsentTexts.For(new CultureInfo("pt-BR")))
            .Add(component => component.Class, "mine")
            .AddUnmatched("data-test", "preferences"));

        // Assert
        var section = cut.Find("section");
        cut.Find("#" + section.GetAttribute("aria-labelledby")).TextContent.ShouldBe("Preferências de cookies");
        section.GetAttribute("class").ShouldBe("consent-preferences mine");
        section.GetAttribute("data-test").ShouldBe("preferences");
        cut.FindAll("button").Select(button => button.TextContent).ShouldBeEquivalentTo("Salvar minhas escolhas", "Retirar consentimento");
    }

    [Fact]
    public void The_preferences_take_their_words_from_the_current_UI_culture_when_none_are_given()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);
        using var culture = new UiCulture("pt-BR");

        // Act
        var cut = Render<ConsentPreferences>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        cut.Find(".consent-preferences__title").TextContent.ShouldBe("Preferências de cookies");
    }

    [Fact]
    public void The_preferences_refuse_to_render_without_an_HTTP_context()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var render = () => Render<ConsentPreferences>();

        // Assert
        var failure = render.ShouldThrow<InvalidOperationException>();
        failure.Message.ShouldContain("HttpContext", StringComparison.Ordinal);
    }
}
