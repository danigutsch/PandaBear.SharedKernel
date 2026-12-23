using System.Globalization;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests the consent banner: when it shows, what it offers, what it posts and how assistive technology meets it.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ConsentBannerTests : BunitContext
{
    private static readonly ConsentTexts Portuguese = ConsentTexts.For(new CultureInfo("pt-BR"));
    private static readonly ConsentTexts English = ConsentTexts.For(new CultureInfo("en"));

    [Fact]
    public void The_banner_is_hidden_when_nothing_needs_consent()
    {
        // Arrange
        using var site = ConsentSite.Create();
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        cut.Markup.ShouldBeEmpty("no declaration needs consent, so there is nothing to ask");
    }

    [Fact]
    public void The_banner_is_hidden_after_the_visitor_decided()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit(granted: [])));

        // Assert
        cut.Markup.ShouldBeEmpty("a valid decision answers the question for the current catalog version");
    }

    [Fact]
    public void The_banner_is_hidden_when_a_privacy_signal_already_answered()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit(headers: ("Sec-GPC", "1"))));

        // Assert
        cut.Markup.ShouldBeEmpty("Global Privacy Control denies the categories, so the visitor is not asked");
    }

    [Fact]
    public void The_banner_shows_when_a_decision_is_needed()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, English));

        // Assert
        cut.Find(".consent-banner__title").TextContent.ShouldBe("Cookies and privacy");
        cut.FindAll("form").ShouldHaveSingleItem();
    }

    [Fact]
    public void The_banner_shows_the_links_of_the_application_before_the_buttons()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters
            .AddCascadingValue(site.Visit())
            .AddChildContent("<a href=\"/cookies\">Cookie policy</a>"));

        // Assert
        var link = cut.Find(".consent-banner__more a");
        link.GetAttribute("href").ShouldBe("/cookies");
        cut.Markup.IndexOf("consent-banner__more", StringComparison.Ordinal).ShouldBeLessThan(cut.Markup.IndexOf("<form", StringComparison.Ordinal));
    }

    [Fact]
    public void The_banner_adds_no_element_when_the_application_gives_no_links()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        cut.FindAll(".consent-banner__more").ShouldBeEmpty();
    }

    [Fact]
    public void The_banner_is_a_non_modal_dialog_named_and_described_by_its_own_text_and_traps_no_focus()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, English));

        // Assert
        var dialog = cut.Find("[role=dialog]");
        var title = cut.Find("#" + dialog.GetAttribute("aria-labelledby"));
        title.TextContent.ShouldBe("Cookies and privacy");
        title.TagName.ShouldBe("H2");
        cut.Find("#" + dialog.GetAttribute("aria-describedby")).TextContent.ShouldStartWith("We use cookies", StringComparison.Ordinal);
        dialog.HasAttribute("aria-modal").ShouldBeFalse("a modal dialog would ask for a focus trap");
        cut.FindAll("[tabindex],[autofocus]").ShouldBeEmpty("nothing moves or holds the focus");
        cut.FindAll("script").ShouldBeEmpty("the banner works without JavaScript");
    }

    [Fact]
    public void Accept_all_reject_all_and_choose_have_the_same_look_and_each_can_be_used_with_the_keyboard()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, English));

        // Assert
        var controls = cut.FindAll(".consent-banner__actions > button, .consent-banner__actions > details > summary");
        controls.Select(control => control.TextContent).ShouldBeEquivalentTo("Accept all", "Reject all", "Choose");
        controls.Select(control => control.GetAttribute("class")).Distinct().ShouldHaveSingleItem("the three controls carry the same class and no modifier").ShouldBe("consent-button");
        cut.FindAll("[tabindex]").ShouldBeEmpty("buttons and summary are focusable natively, in reading order");
    }

    [Fact]
    public void No_category_is_preselected_and_the_categories_come_from_the_catalog_that_need_consent()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics, Features.Marketing]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, English));

        // Assert
        var boxes = cut.FindAll("input[type=checkbox]");
        boxes.Select(box => box.GetAttribute("value")).ShouldBeEquivalentTo("Analytics", "Marketing");
        boxes.ShouldAllSatisfy(box => box.HasAttribute("checked").ShouldBeFalse("choosing is the visitor's act"));
        boxes.ShouldAllSatisfy(box => box.GetAttribute("name").ShouldBe("categories"));
        cut.FindAll("label").Select(label => label.TextContent).ShouldBeEquivalentTo("Analytics", "Marketing");
    }

    [Fact]
    public void A_category_that_no_declaration_needs_consent_for_is_not_offered()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics, Features.SelfHostedCounter]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, English));

        // Assert
        cut.FindAll("input[type=checkbox]").Select(box => box.GetAttribute("value")).ShouldBeEquivalentTo("Analytics");
        cut.Markup.ShouldNotContain("StrictlyNecessary", StringComparison.Ordinal);
    }

    [Fact]
    public void Each_checkbox_has_a_label_and_a_description_that_assistive_technology_reads()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, English));

        // Assert
        var box = cut.Find("input[type=checkbox]");
        cut.Find($"label[for={box.Id}]").TextContent.ShouldBe("Analytics");
        cut.Find("#" + box.GetAttribute("aria-describedby")).TextContent.ShouldStartWith("Help us understand", StringComparison.Ordinal);
        cut.Find("fieldset legend").TextContent.ShouldBe("Choose what you allow");
    }

    [Fact]
    public void The_forms_post_to_the_consent_endpoints_with_the_antiforgery_token_and_the_page_to_come_back_to()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit("/tours/china", "?page=2", "/app")).Add(component => component.Texts, English));

        // Assert
        var form = cut.Find("form");
        form.GetAttribute("method").ShouldBe("post");
        cut.Find("input[type=hidden][name=__RequestVerificationToken]").GetAttribute("value").ShouldBe("request-token");
        cut.Find("input[type=hidden][name=returnUrl]").GetAttribute("value").ShouldBe("/tours/china?page=2");
        var actions = cut.FindAll("button[formaction]").Select(button => (button.TextContent, button.GetAttribute("formaction")));
        actions.ShouldBeEquivalentTo(("Accept all", "/app/consent/accept"), ("Reject all", "/app/consent/reject"), ("Save my choices", "/app/consent/save"));
    }

    [Fact]
    public void The_endpoint_prefix_of_the_consent_settings_is_used()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics], configure: options => options.EndpointPrefix = "/privacy/choice");
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, English));

        // Assert
        cut.FindAll("button[formaction]").Select(button => button.GetAttribute("formaction")).ShouldBeEquivalentTo("/privacy/choice/accept", "/privacy/choice/reject", "/privacy/choice/save");
    }

    [Fact]
    public void The_return_address_is_the_root_when_the_request_has_no_path()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit(string.Empty)).Add(component => component.Texts, English));

        // Assert
        cut.Find("input[name=returnUrl]").GetAttribute("value").ShouldBe("/");
    }

    [Fact]
    public void The_banner_speaks_brazilian_portuguese_when_asked_to()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics, Features.Marketing]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, Portuguese));

        // Assert
        cut.Find(".consent-banner__title").TextContent.ShouldBe("Cookies e privacidade");
        cut.FindAll(".consent-banner__actions > button, summary").Select(control => control.TextContent).ShouldBeEquivalentTo("Aceitar todos", "Rejeitar todos", "Escolher");
        cut.FindAll("label").Select(label => label.TextContent).ShouldBeEquivalentTo("Análise", "Marketing");
    }

    [Fact]
    public void The_banner_takes_its_words_from_the_current_UI_culture_when_none_are_given()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);
        using var culture = new UiCulture("pt-BR");

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()));

        // Assert
        cut.Find(".consent-banner__title").TextContent.ShouldBe("Cookies e privacidade");
    }

    [Fact]
    public void A_culture_without_a_file_falls_back_to_english()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, ConsentTexts.For(new CultureInfo("ja-JP"))));

        // Assert
        cut.Find(".consent-banner__title").TextContent.ShouldBe("Cookies and privacy");
    }

    [Fact]
    public void An_application_replaces_a_word_without_touching_the_others()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);
        var texts = ConsentTexts.For(new CultureInfo("en"), new Dictionary<string, string> { ["AcceptAll"] = "Allow everything" });

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, texts));

        // Assert
        cut.FindAll(".consent-banner__actions > button, summary").Select(control => control.TextContent).ShouldBeEquivalentTo("Allow everything", "Reject all", "Choose");
    }

    [Fact]
    public void Class_and_attributes_reach_the_root_element()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var cut = Render<ConsentBanner>(parameters => parameters
            .AddCascadingValue(site.Visit())
            .Add(component => component.Class, "mine")
            .AddUnmatched("data-test", "banner"));

        // Assert
        var dialog = cut.Find("[role=dialog]");
        dialog.GetAttribute("class").ShouldBe("consent-banner mine");
        dialog.GetAttribute("data-test").ShouldBe("banner");
    }

    [Fact]
    public void The_banner_refuses_to_render_without_an_HTTP_context()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics]);
        site.Install(this);

        // Act
        var render = () => Render<ConsentBanner>();

        // Assert
        var failure = render.ShouldThrow<InvalidOperationException>();
        failure.Message.ShouldContain("HttpContext", StringComparison.Ordinal);
    }
}
