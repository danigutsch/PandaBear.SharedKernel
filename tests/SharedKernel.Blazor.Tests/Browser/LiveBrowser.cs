using Microsoft.Playwright;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>Opens the live page in Chromium and records what it asks the host for.</summary>
internal static class LiveBrowser
{
    /// <summary>The path of the script of the island, as the island imports it.</summary>
    public const string ScriptPath = "./_content/PandaBear.SharedKernel.Blazor/PandaBear.SharedKernel.Blazor.lib.module.js";

    private const string State = "globalThis[Symbol.for('PandaBear.SharedKernel.Blazor.LiveRefresh')]";

    /// <summary>Opens the page, records its requests of the page's path and waits until the island listens.</summary>
    /// <param name="browser">The browser.</param>
    /// <param name="host">The host.</param>
    /// <returns>The page, which the caller closes, and the record of its requests, responses and failures, in order.</returns>
    public static async Task<(IPage Page, List<string> Traffic)> OpenLivePage(this IBrowser browser, LiveHost host)
    {
        var (page, traffic) = await browser.NewLivePage();
        await page.GotoAsync(host.Page.ToString());
        await page.WaitForSelectorAsync(InteractiveMarker.ReadySelector, new PageWaitForSelectorOptions { State = WaitForSelectorState.Attached });
        await host.Signals.WaitForSubscriptions(1).Guarded();
        return (page, traffic);
    }

    /// <summary>Creates a page that records its requests of the live page's path, without opening the live page.</summary>
    /// <param name="browser">The browser.</param>
    /// <returns>The page, which the caller closes, and the record of its requests, responses and failures, in order.</returns>
    public static async Task<(IPage Page, List<string> Traffic)> NewLivePage(this IBrowser browser)
    {
        var page = await browser.NewPageAsync();
        List<string> traffic = [];
        page.Request += (_, request) => Record(traffic, "asked", request, null);
        page.Response += (_, response) => Record(traffic, "answered", response.Request, response.Status.ToString(System.Globalization.CultureInfo.InvariantCulture));
        page.RequestFailed += (_, request) => Record(traffic, "failed", request, request.Failure);
        return (page, traffic);
    }

    /// <summary>Waits until Blazor has started the script of the island, which then hears every enhanced navigation of the document.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task that completes when the script listens.</returns>
    public static async Task WaitForLiveRefreshScript(this IPage page) => await page.WaitForFunctionAsync("() => " + State + "?.listening === true");

    /// <summary>Asks the script of the island for a refresh the way the fallback interval of the island does.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Whether the refresh started.</returns>
    public static async Task<bool> AskForTimedRefresh(this IPage page) =>
        await page.EvaluateAsync<bool>("async path => (await import(new URL(path, document.baseURI).href)).refresh(true)", ScriptPath);

    private static void Record(List<string> traffic, string what, IRequest request, string? detail)
    {
        var address = new Uri(request.Url);
        if (!address.AbsolutePath.Equals(LivePage.Path, StringComparison.Ordinal))
        {
            return;
        }

        lock (traffic)
        {
            traffic.Add($"{what} {request.Method} {address.PathAndQuery}{(detail is null ? string.Empty : " " + detail)}");
        }
    }
}
