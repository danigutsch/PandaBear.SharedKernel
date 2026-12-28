using Microsoft.Playwright;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>
/// Tests in Chromium, with the keyboard, the skip link that the component renders and the shipped component styles. They skip when the
/// browser is not installed.
/// </summary>
[Testing.TestScope(Testing.TestScope.System)]
public sealed class SkipLinkBrowserTests(ChromiumFixture chromium) : IClassFixture<ChromiumFixture>
{
    [ChromiumFact]
    public async Task Link_is_out_of_sight_until_the_tab_key_shows_it_at_touch_size_with_a_focus_outline()
    {
        // Arrange
        var page = await chromium.Browser.OpenSkipLinkPage();
        var hidden = await page.SkipLinkEdges();

        // Act
        await page.Keyboard.PressAsync("Tab");

        // Assert
        await Assertions.Expect(page.Locator(SkipLinkPage.Link)).ToBeFocusedAsync();
        var shown = await page.SkipLinkEdges();
        var outline = await page.Locator(SkipLinkPage.Link).EvaluateAsync<string>("element => getComputedStyle(element).outlineStyle + ' ' + getComputedStyle(element).outlineWidth");
        await page.CloseAsync();
        hidden.Bottom.ShouldBeLessThanOrEqualTo(0);
        shown.Top.ShouldBeGreaterThanOrEqualTo(0);
        shown.Height.ShouldBeGreaterThanOrEqualTo(44);
        outline.ShouldBe("solid 3px");
    }

    [ChromiumFact]
    public async Task Following_the_link_stays_on_the_page_and_moves_focus_to_the_main_content()
    {
        // Arrange
        var page = await chromium.Browser.OpenSkipLinkPage();
        await page.Keyboard.PressAsync("Tab");

        // Act
        await page.Keyboard.PressAsync("Enter");

        // Assert
        await Assertions.Expect(page.Locator(SkipLinkPage.Main)).ToBeFocusedAsync();
        var address = page.Url;
        var hidden = await page.SkipLinkEdges();
        await page.CloseAsync();
        address.ShouldBe(SkipLinkPage.Address + "#main-content");
        hidden.Bottom.ShouldBeLessThanOrEqualTo(0);
    }

    [ChromiumFact]
    public async Task An_app_rule_overrides_the_colors_of_the_skip_link()
    {
        // Act
        var shipped = await chromium.Browser.ComputedStyle(Stylesheets.Components, string.Empty, "<a id=\"probe\" class=\"skip-link\" href=\"#main\">Skip</a>", "backgroundColor");
        var overridden = await chromium.Browser.ComputedStyle(Stylesheets.Components, ".skip-link { background-color: rgb(0, 0, 0); }", "<a id=\"probe\" class=\"skip-link\" href=\"#main\">Skip</a>", "backgroundColor");

        // Assert
        shipped.ShouldBe("rgb(36, 86, 199)");
        overridden.ShouldBe("rgb(0, 0, 0)");
    }
}
