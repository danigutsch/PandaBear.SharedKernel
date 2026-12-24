namespace SharedKernel.Blazor.Site.Tests;

/// <summary>Tests the stylesheet rules of the footer tones, the separated list and the tap targets on narrow screens.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class SiteFooterStylesheetTests
{
    [Fact]
    public void A_primary_footer_is_a_full_width_band_of_the_primary_colour_in_the_light_scheme()
    {
        // Act
        var css = File.ReadAllText(SiteFiles.StylesheetPath());
        var rule = SiteFiles.Rule(css, ".site-footer--primary");

        // Assert
        rule.ShouldContain("color-scheme: light", StringComparison.Ordinal);
        rule.ShouldContain("width: 100%", StringComparison.Ordinal);
        rule.ShouldContain("padding: var(--site-space-5) max(var(--site-space-3), (100% - var(--site-content-width)) / 2) var(--site-space-4)", StringComparison.Ordinal);
        rule.ShouldContain("border-top: 0", StringComparison.Ordinal);
        rule.ShouldContain("background: var(--site-color-primary)", StringComparison.Ordinal);
        rule.ShouldContain("color: var(--site-color-on-primary)", StringComparison.Ordinal);
        SiteFiles.Rule(css, ".site-footer--text-center").ShouldContain("text-align: center", StringComparison.Ordinal);
    }

    [Fact]
    public void The_footer_spaces_its_lines_with_a_gap_and_sets_an_address_upright()
    {
        // Act
        var css = File.ReadAllText(SiteFiles.StylesheetPath());

        // Assert
        SiteFiles.Rule(css, ".site-footer__content").ShouldContain("gap: var(--site-space-2)", StringComparison.Ordinal);
        SiteFiles.Rule(css, ":is(.site-footer__content, .site-footer__legal) > p").ShouldContain("margin: 0", StringComparison.Ordinal);
        SiteFiles.Rule(css, ".site-footer address").ShouldContain("font-style: normal", StringComparison.Ordinal);
    }

    [Fact]
    public void Separated_items_stay_together_and_the_bar_has_empty_alternative_text()
    {
        // Act
        var css = File.ReadAllText(SiteFiles.StylesheetPath());
        var item = SiteFiles.Rule(css, ".site-separated-list__item");
        var bar = SiteFiles.Rule(css, ".site-separated-list__item + .site-separated-list__item::before");

        // Assert
        SiteFiles.Rule(css, ".site-separated-list").ShouldContain("list-style: none", StringComparison.Ordinal);
        item.ShouldContain("display: inline-block", StringComparison.Ordinal);
        item.ShouldContain("overflow-wrap: anywhere", StringComparison.Ordinal);
        bar.ShouldContain("content: \"|\" / \"\";", StringComparison.Ordinal);
    }

    [Fact]
    public void A_language_button_is_a_44px_tap_target_that_looks_like_a_language_link()
    {
        // Act
        var css = File.ReadAllText(SiteFiles.StylesheetPath());
        var button = SiteFiles.Rule(css, ".site-language-switcher button");
        var current = SiteFiles.Rule(css, ".site-language-switcher button[aria-current=\"true\"]");

        // Assert
        button.ShouldContain("min-block-size: 2.75rem", StringComparison.Ordinal);
        button.ShouldContain("min-inline-size: 2.75rem", StringComparison.Ordinal);
        button.ShouldContain("font: inherit", StringComparison.Ordinal);
        current.ShouldContain("background: var(--site-color-primary)", StringComparison.Ordinal);
        current.ShouldContain("color: var(--site-color-on-primary)", StringComparison.Ordinal);
    }

    [Fact]
    public void Footer_and_language_links_are_44px_tap_targets_below_the_breakpoint_and_pager_links_always()
    {
        // Arrange
        var css = File.ReadAllText(SiteFiles.StylesheetPath());

        // Act
        var narrow = css[css.IndexOf("@media (width < 48rem) {", StringComparison.Ordinal)..];

        // Assert
        narrow.ShouldStartWith("""
            @media (width < 48rem) {
                .site-footer a:not(.site-floating-link),
                .site-language-switcher a {
                    display: inline-flex;
                    align-items: center;
                    min-block-size: 2.75rem;
                }

                .site-language-switcher a {
                    justify-content: center;
                    min-inline-size: 2.75rem;
                }
            }
            """, StringComparison.Ordinal);
        SiteFiles.Rule(css, ".site-pager a").ShouldContain("min-block-size: 2.75rem", StringComparison.Ordinal);
    }

    [Fact]
    public void A_primary_footer_shares_every_inversion_of_the_primary_band()
    {
        // Arrange
        var css = File.ReadAllText(SiteFiles.StylesheetPath());
        const string Inverted = ":is(.site-band--primary, .site-band--image, .site-hero--cover, .site-footer--primary)";

        // Act
        var lists = System.Text.RegularExpressions.Regex.Matches(css, @"^:is\(\.site-band--primary[^)]*\)", System.Text.RegularExpressions.RegexOptions.Multiline, TimeSpan.FromSeconds(1))
            .Select(match => match.Value)
            .ToArray();

        // Assert
        lists.Length.ShouldBeGreaterThanOrEqualTo(10);
        lists.ShouldAllSatisfy(list => list.ShouldBe(Inverted));
        SiteFiles.Rule(css, Inverted + " :is(h1, h2, h3, h4, h5, h6").ShouldContain("color: inherit", StringComparison.Ordinal);
        SiteFiles.Rule(css, Inverted + " a:not(.site-button)").ShouldContain("color: inherit", StringComparison.Ordinal);
        SiteFiles.Rule(css, Inverted + " :focus-visible").ShouldContain("outline-color: var(--site-color-on-primary)", StringComparison.Ordinal);
        SiteFiles.Rule(css, Inverted + " .site-divider").ShouldContain("background: currentColor", StringComparison.Ordinal);
        SiteFiles.Rule(css, Inverted + " .site-button--primary").ShouldContain("background: var(--site-color-on-primary)", StringComparison.Ordinal);
        SiteFiles.Rule(css, Inverted + " .site-card--plain .site-card__eyebrow").ShouldContain("color: inherit", StringComparison.Ordinal);
        css.ShouldNotContain(".site-footer--primary .site-button--primary {", StringComparison.Ordinal);
    }
}
