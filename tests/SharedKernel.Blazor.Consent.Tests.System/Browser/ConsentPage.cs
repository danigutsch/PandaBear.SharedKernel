using System.Globalization;
using Microsoft.Playwright;
using SharedKernel.AspNetCore.Consent;

namespace SharedKernel.Blazor.Consent.Tests.System.Browser;

/// <summary>Opens JavaScript-free Chromium contexts and reads what the consent tests compare: focus rings, styles and the stored decision.</summary>
internal static class ConsentPage
{
    /// <summary>Tells whether an element shows a focus indicator: an outline with a width, or a box shadow.</summary>
    /// <param name="focused">The element.</param>
    /// <returns><see langword="true" /> when it shows one.</returns>
    public static async Task<bool> FocusRing(ILocator focused) => await focused.EvaluateAsync<bool>(
        "el => { const s = getComputedStyle(el); return (s.outlineStyle !== 'none' && parseFloat(s.outlineWidth) > 0) || s.boxShadow !== 'none'; }");

    /// <summary>Gets a computed style property of the first element that matches a selector.</summary>
    /// <param name="page">The page.</param>
    /// <param name="selector">The CSS selector.</param>
    /// <param name="property">The camel-case property name.</param>
    /// <returns>The computed value.</returns>
    public static async Task<string> Style(IPage page, string selector, string property) =>
        await page.Locator(selector).First.EvaluateAsync<string>($"el => getComputedStyle(el).{property}");

    /// <summary>Presses Tab, at most 40 times, until the focused element matches a selector.</summary>
    /// <param name="page">The page.</param>
    /// <param name="selector">The CSS selector.</param>
    /// <returns><see langword="true" /> when the focus reached such an element.</returns>
    public static async Task<bool> TabsUntilFocusIn(IPage page, string selector)
    {
        for (var tab = 0; tab < 40; tab++)
        {
            await page.Keyboard.PressAsync("Tab");
            if (await page.EvaluateAsync<bool>("selector => document.activeElement?.matches(selector) === true", selector))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the optional categories of the stored decision as a bit mask.</summary>
    /// <param name="context">The context.</param>
    /// <returns>The mask.</returns>
    public static async Task<int> Decision(IBrowserContext context)
    {
        var cookies = await context.CookiesAsync();
        var value = cookies.Single(cookie => cookie.Name == ConsentOptions.DefaultCookieName).Value;
        return int.Parse(value.Split('.')[1], CultureInfo.InvariantCulture);
    }

    /// <summary>Opens a context with JavaScript turned off.</summary>
    /// <param name="browser">The browser.</param>
    /// <param name="width">The viewport width in CSS pixels.</param>
    /// <param name="scheme">The colour scheme the browser prefers.</param>
    /// <returns>The context.</returns>
    public static async Task<IBrowserContext> Open(IBrowser browser, int width = 1280, ColorScheme scheme = ColorScheme.Light) =>
        await browser.NewContextAsync(new BrowserNewContextOptions
        {
            JavaScriptEnabled = false,
            ViewportSize = new ViewportSize { Width = width, Height = 800 },
            ColorScheme = scheme,
        });
}
