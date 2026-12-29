using Microsoft.Playwright;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>
/// Tests the live refresh island in Chromium on a statically rendered page with an enhanced form whose handler changes the data the
/// page listens to. They skip when the browser is not installed.
/// </summary>
[Testing.TestScope(Testing.TestScope.System)]
public sealed class LiveRefreshBrowserTests(ChromiumFixture chromium) : IClassFixture<ChromiumFixture>
{
    [ChromiumFact]
    public async Task The_answer_to_a_posted_form_wins_over_the_refresh_its_own_change_causes()
    {
        // Arrange
        await using var host = await LiveHost.Start();
        var (page, traffic) = await chromium.Browser.OpenLivePage(host);
        await page.Locator("#" + LivePage.TextId).FillAsync("first");

        // Act
        await page.Locator("#" + LivePage.AddId).ClickAsync();

        // Assert
        await page.ShouldShowTheAnswer("Saved first", traffic);
        await page.CloseAsync();
    }

    [ChromiumFact]
    public async Task A_refresh_that_comes_while_the_form_post_is_in_flight_waits_for_its_answer()
    {
        // Arrange
        await using var host = await LiveHost.Start();
        var (page, traffic) = await chromium.Browser.OpenLivePage(host);
        await page.Locator("#" + LivePage.TextId).FillAsync("first");
        host.Notes.Hold();

        // Act
        await page.Locator("#" + LivePage.AddId).ClickAsync();
        await host.Signals.WaitForHandled(1).Guarded();
        host.Notes.Release();

        // Assert
        await page.ShouldShowTheAnswer("Saved first", traffic);
        await page.CloseAsync();
    }

    [ChromiumFact]
    public async Task The_script_hears_navigations_before_the_island_is_interactive()
    {
        // Arrange
        await using var host = await LiveHost.Start();
        var (page, _) = await chromium.Browser.NewLivePage();
        var circuit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await page.RouteAsync("**/_blazor/negotiate**", async route =>
        {
            await circuit.Task;
            await route.ContinueAsync();
        });

        // Act
        await page.GotoAsync(host.Page.ToString());
        await page.WaitForLiveRefreshScript();
        var interactive = await page.Locator(InteractiveMarker.ReadySelector).CountAsync();

        // Assert
        circuit.SetResult();
        await page.WaitForSelectorAsync(InteractiveMarker.ReadySelector, new PageWaitForSelectorOptions { State = WaitForSelectorState.Attached });
        await page.CloseAsync();
        interactive.ShouldBe(0);
    }

    [ChromiumFact]
    public async Task A_change_from_elsewhere_refreshes_the_page_and_keeps_only_the_typed_text_of_a_permanent_field()
    {
        // Arrange
        await using var host = await LiveHost.Start();
        var (page, _) = await chromium.Browser.OpenLivePage(host);
        await page.Locator("#" + LivePage.TextId).FillAsync("a draft");
        await page.Locator("#" + LivePage.PlainId).FillAsync("a remark");

        // Act
        host.Notes.Touch();

        // Assert
        await Assertions.Expect(page.Locator("#" + LivePage.RevisionId)).ToHaveTextAsync("1");
        await Assertions.Expect(page.Locator("#" + LivePage.TextId)).ToHaveValueAsync("a draft");
        await Assertions.Expect(page.Locator("#" + LivePage.PlainId)).ToHaveValueAsync(string.Empty);
        await page.CloseAsync();
    }

    [ChromiumFact]
    public async Task A_permanent_field_whose_value_changes_with_its_own_post_starts_empty_after_the_post()
    {
        // Arrange
        await using var host = await LiveHost.Start();
        var (page, traffic) = await chromium.Browser.OpenLivePage(host);
        await page.Locator("#" + LivePage.TextId).FillAsync("first");

        // Act
        await page.Locator("#" + LivePage.AddId).ClickAsync();

        // Assert
        await page.ShouldShowTheAnswer("Saved first", traffic);
        await Assertions.Expect(page.Locator("#" + LivePage.NotesId + " li")).ToHaveTextAsync("first");
        await Assertions.Expect(page.Locator("#" + LivePage.TextId)).ToHaveValueAsync(string.Empty);
        await page.CloseAsync();
    }

    [ChromiumFact]
    public async Task A_navigation_whose_request_failed_holds_a_refresh_back_only_until_the_second_timed_request()
    {
        // Arrange
        await using var host = await LiveHost.Start();
        var (page, _) = await chromium.Browser.OpenLivePage(host);
        await page.RouteAsync("**" + LivePage.Path, async route =>
        {
            if (route.Request.Method == "POST")
            {
                await route.AbortAsync();
            }
            else
            {
                await route.ContinueAsync();
            }
        });
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        page.RequestFailed += (_, _) => failed.TrySetResult();
        await page.Locator("#" + LivePage.AddId).ClickAsync();
        await failed.Task.Guarded();
        host.Notes.Touch();
        await host.Signals.WaitForHandled(1).Guarded();

        // Act
        var first = await page.AskForTimedRefresh();
        var second = await page.AskForTimedRefresh();

        // Assert
        await Assertions.Expect(page.Locator("#" + LivePage.RevisionId)).ToHaveTextAsync("1");
        await page.CloseAsync();
        first.ShouldBeFalse("the navigation in flight is given until the next timed request");
        second.ShouldBeTrue("a navigation still in flight at the second timed request in a row is lost");
    }
}
