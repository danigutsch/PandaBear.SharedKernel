using System.Text.RegularExpressions;
using Microsoft.Playwright;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.System.Browser;

/// <summary>
/// Tests the consent banner, the preferences form and the cookie policy table in Chromium with JavaScript turned off, as static server
/// rendering promises: what assistive technology is told, the keyboard, the stored decision and the small and dark presentations. They skip
/// when the browser is not installed.
/// </summary>
[Testing.TestScope(Testing.TestScope.System)]
public sealed class ConsentBrowserTests(ChromiumFixture chromium, ConsentHost host) : IClassFixture<ChromiumFixture>, IClassFixture<ConsentHost>
{
    private const int AnalyticsMask = 1 << (int)ConsentCategory.Analytics;

    [ChromiumFact]
    public async Task The_banner_is_a_dialog_with_a_name_and_a_description_and_the_page_passes_the_structural_checks()
    {
        // Arrange
        await using var context = await ConsentPage.Open(chromium.Browser);
        var page = await context.NewPageAsync();

        // Act
        await page.GotoAsync(host.BaseUri.ToString());

        // Assert
        var dialog = page.GetByRole(AriaRole.Dialog, new PageGetByRoleOptions { Name = "Cookies and privacy", Exact = true });
        await Assertions.Expect(dialog).ToHaveCountAsync(1);
        await Assertions.Expect(dialog).ToHaveAccessibleDescriptionAsync(new Regex("^We use cookies"));
        await page.ShouldHaveAccessibleStructure();
        await page.ShouldHaveSingleLevelOneHeading();
        await page.ShouldHaveLanguage("en");
        await page.ShouldHaveNoUnnamedLinksOrButtons();
        await page.ShouldHaveNoUnlabelledControls();
    }

    [ChromiumFact]
    public async Task Tab_reaches_accept_reject_and_choose_in_that_order_each_shows_a_focus_ring_and_enter_activates_it()
    {
        // Arrange
        await using var context = await ConsentPage.Open(chromium.Browser);
        var page = await context.NewPageAsync();
        await page.GotoAsync(host.BaseUri.ToString());
        var focused = page.Locator(":focus");

        // Act
        await page.Keyboard.PressAsync("Tab");
        var acceptRing = await ConsentPage.FocusRing(focused);
        await Assertions.Expect(focused).ToHaveTextAsync("Accept all");
        await page.Keyboard.PressAsync("Tab");
        var rejectRing = await ConsentPage.FocusRing(focused);
        await Assertions.Expect(focused).ToHaveTextAsync("Reject all");
        await page.Keyboard.PressAsync("Tab");
        var chooseRing = await ConsentPage.FocusRing(focused);
        await Assertions.Expect(focused).ToHaveTextAsync("Choose");
        await page.Keyboard.PressAsync("Enter");

        // Assert
        acceptRing.ShouldBeTrue();
        rejectRing.ShouldBeTrue();
        chooseRing.ShouldBeTrue();
        await Assertions.Expect(page.Locator(".consent-banner__choose")).ToHaveAttributeAsync("open", string.Empty);
        await page.Keyboard.PressAsync("Shift+Tab");
        await Assertions.Expect(focused).ToHaveTextAsync("Reject all");
        await page.Keyboard.PressAsync("Enter");
        await Assertions.Expect(page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        var decision = await ConsentPage.Decision(context);
        decision.ShouldBe(0);
    }

    [ChromiumFact]
    public async Task Reject_all_stores_a_rejection_hides_the_banner_on_the_next_page_and_keeps_a_way_to_the_preferences()
    {
        // Arrange
        await using var context = await ConsentPage.Open(chromium.Browser);
        var page = await context.NewPageAsync();
        await page.GotoAsync(host.BaseUri.ToString());

        // Act
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Reject all", Exact = true }).ClickAsync();

        // Assert
        await Assertions.Expect(page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        var decision = await ConsentPage.Decision(context);
        decision.ShouldBe(0);
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Consent demo", Level = 1 })).ToBeVisibleAsync();
        await page.ReloadAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        var link = page.GetByRole(AriaRole.Link, new PageGetByRoleOptions { Name = "Cookie preferences", Exact = true });
        await Assertions.Expect(link).ToBeVisibleAsync();
        await link.ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new PageGetByRoleOptions { Name = "Cookie preferences", Level = 2 })).ToBeVisibleAsync();
    }

    [ChromiumFact]
    public async Task Choose_opens_unchecked_labelled_categories_and_save_stores_only_the_checked_one()
    {
        // Arrange
        await using var context = await ConsentPage.Open(chromium.Browser);
        var page = await context.NewPageAsync();
        await page.GotoAsync(host.BaseUri.ToString());

        // Act
        await page.Locator(".consent-banner summary").ClickAsync();

        // Assert
        var boxes = page.GetByRole(AriaRole.Checkbox);
        await Assertions.Expect(boxes).ToHaveCountAsync(2);
        await Assertions.Expect(boxes.Nth(0)).ToHaveAccessibleNameAsync("Analytics");
        await Assertions.Expect(boxes.Nth(1)).ToHaveAccessibleNameAsync("Marketing");
        await Assertions.Expect(boxes.Nth(0)).Not.ToBeCheckedAsync();
        await Assertions.Expect(boxes.Nth(1)).Not.ToBeCheckedAsync();
        await page.ShouldHaveNoUnlabelledControls();
        await page.ShouldHaveNoUnnamedLinksOrButtons();
        await boxes.Nth(0).CheckAsync();
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Save my choices", Exact = true }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        var decision = await ConsentPage.Decision(context);
        decision.ShouldBe(AnalyticsMask);
    }

    [ChromiumFact]
    public async Task Withdrawing_in_the_preferences_stores_a_rejection_and_shows_nothing_allowed()
    {
        // Arrange
        await using var context = await ConsentPage.Open(chromium.Browser);
        var page = await context.NewPageAsync();
        await page.GotoAsync(host.BaseUri.ToString());
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Accept all", Exact = true }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        await page.GotoAsync(new Uri(host.BaseUri, "preferences").ToString());
        await Assertions.Expect(page.Locator(".consent-preferences__status")).ToContainTextAsync("Analytics");
        await Assertions.Expect(page.Locator("#consent-preferences-category-analytics")).ToBeCheckedAsync();

        // Act
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Withdraw consent", Exact = true }).ClickAsync();

        // Assert
        await Assertions.Expect(page.Locator(".consent-preferences__status")).ToHaveTextAsync("You currently allow no optional category.");
        await Assertions.Expect(page.Locator("#consent-preferences-category-analytics")).Not.ToBeCheckedAsync();
        var decision = await ConsentPage.Decision(context);
        decision.ShouldBe(0);
    }

    [ChromiumFact]
    public async Task The_policy_tables_have_column_headers_a_caption_and_a_scroll_region_a_keyboard_reaches()
    {
        // Arrange
        await using var context = await ConsentPage.Open(chromium.Browser);
        var page = await context.NewPageAsync();
        await page.GotoAsync(new Uri(host.BaseUri, "preferences").ToString());
        await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Reject all", Exact = true }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Dialog)).ToHaveCountAsync(0);
        var tables = page.Locator(".consent-policy table");

        // Act
        var reached = await ConsentPage.TabsUntilFocusIn(page, ".consent-policy__scroll");

        // Assert
        reached.ShouldBeTrue("the first scroll region takes keyboard focus");
        await Assertions.Expect(tables).ToHaveCountAsync(4);
        await Assertions.Expect(page.GetByRole(AriaRole.Table, new PageGetByRoleOptions { Name = "Cookies: Analytics", Exact = true })).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator(".consent-policy table caption")).ToHaveCountAsync(4);
        await Assertions.Expect(page.Locator(".consent-policy thead th:not([scope=col])")).ToHaveCountAsync(0);
        await Assertions.Expect(page.GetByRole(AriaRole.Columnheader)).ToHaveCountAsync(17);
        await Assertions.Expect(page.Locator(".consent-policy__scroll[tabindex='0'][role=region]")).ToHaveCountAsync(4);
        await page.ShouldHaveAccessibleStructure();
    }

    [ChromiumFact]
    public async Task At_320_pixels_the_banner_and_the_policy_tables_do_not_scroll_the_page_sideways()
    {
        // Arrange
        await using var context = await ConsentPage.Open(chromium.Browser, width: 320);
        var page = await context.NewPageAsync();

        // Act
        await page.GotoAsync(host.BaseUri.ToString());
        await page.Locator(".consent-banner summary").ClickAsync();

        // Assert
        await Assertions.Expect(page.GetByRole(AriaRole.Dialog)).ToBeVisibleAsync();
        await page.ShouldNotScrollHorizontally();
        await page.GotoAsync(new Uri(host.BaseUri, "preferences").ToString());
        await Assertions.Expect(page.Locator(".consent-policy table").First).ToBeVisibleAsync();
        await page.ShouldNotScrollHorizontally();
    }

    [ChromiumFact]
    public async Task In_the_dark_colour_scheme_the_banner_text_and_its_buttons_keep_a_contrast_of_at_least_4_5_to_1()
    {
        // Arrange
        await using var context = await ConsentPage.Open(chromium.Browser, scheme: ColorScheme.Dark);
        var page = await context.NewPageAsync();
        await page.GotoAsync(host.BaseUri.ToString());

        // Act
        var surface = await ConsentPage.Style(page, ".consent-banner", "backgroundColor");
        var text = await ConsentPage.Style(page, ".consent-banner__description", "color");
        var button = await ConsentPage.Style(page, ".consent-banner .consent-button", "backgroundColor");
        var onButton = await ConsentPage.Style(page, ".consent-banner .consent-button", "color");

        // Assert
        ContrastRatio.Luminance(surface).ShouldBeLessThan(0.1, "the dark scheme was applied");
        ContrastRatio.Between(text, surface).ShouldBeGreaterThanOrEqualTo(4.5);
        ContrastRatio.Between(onButton, button).ShouldBeGreaterThanOrEqualTo(4.5);
    }
}
