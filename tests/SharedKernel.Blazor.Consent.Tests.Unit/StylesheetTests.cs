using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>Tests the stylesheet: overridable colour tokens, sufficient contrast by default, and a rule for every class the components write.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class StylesheetTests : BunitContext
{
    private const double MinimumTextContrast = 4.5;

    [Theory]
    [InlineData("text", "surface")]
    [InlineData("muted", "surface")]
    [InlineData("on-action", "action")]
    [InlineData("on-action", "action-hover")]
    [InlineData("action", "surface")]
    public void The_default_colours_reach_the_text_contrast_of_four_and_a_half_to_one_in_both_colour_schemes(string foreground, string background)
    {
        // Arrange
        var tokens = ConsentStylesheet.Tokens();

        // Act
        var light = ConsentStylesheet.Contrast(tokens[foreground].Light, tokens[background].Light);
        var dark = ConsentStylesheet.Contrast(tokens[foreground].Dark, tokens[background].Dark);

        // Assert
        light.ShouldBeGreaterThanOrEqualTo(MinimumTextContrast);
        dark.ShouldBeGreaterThanOrEqualTo(MinimumTextContrast);
    }

    [Fact]
    public void The_focus_ring_is_visible_against_the_surface_in_both_colour_schemes()
    {
        // Arrange
        var tokens = ConsentStylesheet.Tokens();

        // Act
        var light = ConsentStylesheet.Contrast(tokens["focus"].Light, tokens["surface"].Light);
        var dark = ConsentStylesheet.Contrast(tokens["focus"].Dark, tokens["surface"].Dark);

        // Assert
        light.ShouldBeGreaterThanOrEqualTo(3);
        dark.ShouldBeGreaterThanOrEqualTo(3);
    }

    [Fact]
    public void Every_colour_is_a_custom_property_that_falls_back_to_the_site_token_so_an_application_can_override_it()
    {
        // Act
        var css = ConsentStylesheet.Text();

        // Assert
        ConsentStylesheet.Tokens().Keys.ShouldBeEquivalentTo("surface", "text", "muted", "border", "action", "action-hover", "on-action", "focus");
        css.ShouldNotContain("color: #", StringComparison.Ordinal);
        css.ShouldNotContain("background: #", StringComparison.Ordinal);
    }

    [Fact]
    public void The_stylesheet_has_a_rule_for_every_class_the_components_write()
    {
        // Arrange
        using var site = ConsentSite.Create([Features.Analytics, Features.Marketing]);
        site.Install(this);
        Services.AddSingleton(Profiles.Large());
        var texts = ConsentTexts.For(new CultureInfo("en"));
        var markup = Render<ConsentBanner>(parameters => parameters.AddCascadingValue(site.Visit()).Add(component => component.Texts, texts)).Markup
            + Render<ConsentPreferences>(parameters => parameters.AddCascadingValue(site.Visit(granted: [ConsentCategory.Analytics])).Add(component => component.Texts, texts)).Markup
            + Render<CookiePolicyTable>(parameters => parameters.Add(component => component.Texts, texts)).Markup
            + Render<PrivacyNotice>(parameters => parameters.Add(component => component.Texts, texts).Add(component => component.PreferencesHref, "/")).Markup;

        // Act
        var classes = ConsentStylesheet.ClassNames(markup);

        // Assert
        var css = ConsentStylesheet.Text();
        classes.ShouldAllSatisfy(name => css.ShouldContain("." + name, StringComparison.Ordinal));
    }
}
