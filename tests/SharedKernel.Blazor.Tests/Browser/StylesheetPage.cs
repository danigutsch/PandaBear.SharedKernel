using Microsoft.Playwright;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>Opens a page in Chromium with a shipped stylesheet and reads what the browser computes.</summary>
internal static class StylesheetPage
{
    /// <summary>Reads a computed style of the element with the id <c>probe</c>.</summary>
    /// <param name="browser">The browser.</param>
    /// <param name="stylesheet">The file name of the shipped stylesheet, which follows the rule of the app in the page.</param>
    /// <param name="appRule">The rule of the app outside a layer; empty for none.</param>
    /// <param name="body">The markup of the body.</param>
    /// <param name="property">The style property in camel case.</param>
    /// <returns>The computed value.</returns>
    public static async Task<string> ComputedStyle(this IBrowser browser, string stylesheet, string appRule, string body, string property)
    {
        var page = await browser.NewPageAsync();
        await page.SetContentAsync(
            "<!DOCTYPE html><html lang=\"en\"><head><title>Layers</title><style>" + appRule + "</style><style>"
            + Stylesheets.Read(stylesheet) + "</style></head><body>" + body + "</body></html>");
        var value = await page.Locator("#probe").EvaluateAsync<string>("(element, name) => getComputedStyle(element)[name]", property);
        await page.CloseAsync();
        return value;
    }
}
