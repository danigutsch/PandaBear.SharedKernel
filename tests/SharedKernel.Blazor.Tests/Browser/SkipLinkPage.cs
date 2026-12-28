using Microsoft.AspNetCore.Components;
using Microsoft.Playwright;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>Opens a page in Chromium that starts with the skip link, as the component renders it, and the shipped component styles.</summary>
internal static class SkipLinkPage
{
    /// <summary>The address of the page, with a query that the link must keep.</summary>
    public const string Address = "http://skip.test/orders/new?draft=1";

    /// <summary>The selector of the skip link.</summary>
    public const string Link = "a.skip-link";

    /// <summary>The selector of the main content, which is the target of the link.</summary>
    public const string Main = "#main-content";

    /// <summary>Opens the page. Its <c>base</c> is the site root, as in a Blazor host, and a link of the header follows the skip link.</summary>
    /// <param name="browser">The browser.</param>
    /// <returns>The page; the caller closes it.</returns>
    public static async Task<IPage> OpenSkipLinkPage(this IBrowser browser)
    {
        var html = "<!DOCTYPE html><html lang=\"en\"><head><title>Orders</title><base href=\"/\"><style>"
            + Stylesheets.Read(Stylesheets.Components) + "</style></head><body>" + await Markup()
            + "<header><a id=\"home\" href=\"/\">Home</a></header><main id=\"main-content\" tabindex=\"-1\"><h1>New order</h1></main></body></html>";
        var page = await browser.NewPageAsync();
        await page.RouteAsync("**/*", async route => await route.FulfillAsync(new RouteFulfillOptions { ContentType = "text/html; charset=utf-8", Body = html }));
        await page.GotoAsync(Address);
        return page;
    }

    /// <summary>Reads the top and bottom edge of the skip link in the viewport and its height, in CSS pixels.</summary>
    /// <param name="page">The page.</param>
    /// <returns>The top edge, the bottom edge and the height.</returns>
    public static async Task<(double Top, double Bottom, double Height)> SkipLinkEdges(this IPage page)
    {
        var edges = await page.Locator(Link).EvaluateAsync<double[]>(
            "element => { const box = element.getBoundingClientRect(); return [box.top, box.bottom, box.height]; }");
        return (edges[0], edges[1], edges[2]);
    }

    private static async Task<string> Markup()
    {
        await using var context = new BunitContext();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(new Uri(Address).PathAndQuery);
        return context.Render<SkipLink>(parameters => parameters.AddChildContent("Skip to content")).Markup;
    }
}
