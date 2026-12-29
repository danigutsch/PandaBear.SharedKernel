using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>Assertions on the live page in Chromium.</summary>
internal static class LiveBrowserShouldExtensions
{
    /// <summary>Checks that the page followed the redirect of its form post and shows the handler's answer.</summary>
    /// <param name="page">The page.</param>
    /// <param name="answer">The answer the handler redirected with.</param>
    /// <param name="traffic">The record of the page's requests, for the failure message.</param>
    /// <returns>A task that completes when the answer is shown.</returns>
    public static async Task ShouldShowTheAnswer(this IPage page, string answer, List<string> traffic)
    {
        try
        {
            await Assertions.Expect(page.Locator("#" + LivePage.ResultId)).ToHaveTextAsync(answer);
            await Assertions.Expect(page).ToHaveURLAsync(new Regex("[?]said="));
        }
        catch (PlaywrightException failure)
        {
            string[] recorded;
            lock (traffic)
            {
                recorded = [.. traffic];
            }

            throw new Xunit.Sdk.XunitException(
                $"The page lost the answer to its own form post. Address: {page.Url}. Traffic:{Environment.NewLine}{string.Join(Environment.NewLine, recorded)}",
                failure);
        }
    }
}
