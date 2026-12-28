using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.AspNetCore.Tests.Component;

/// <summary>
/// Starts hosts with <see cref="StaleFormPage"/>, an API endpoint under <c>/api/orders</c> that answers 400, and the stale form post
/// handling, and builds the form posts of the tests.
/// </summary>
internal static partial class ShowPageAgainTestHost
{
    /// <summary>Starts a host.</summary>
    /// <param name="environment">The environment name.</param>
    /// <returns>The host.</returns>
    public static async Task<PipelineTestHost> Start(string environment = "Production") =>
        await PipelineTestHost.Start(
            environment,
            static services => services.AddRazorComponents(),
            static app =>
            {
                app.UseShowPageAgain();
                app.UseAntiforgery();
                app.MapPost("/api/orders", static () => TypedResults.BadRequest()).DisableAntiforgery();
                app.MapRazorComponents<StaleFormDocument>();
            });

    /// <summary>Posts a form of the page.</summary>
    /// <param name="host">The host.</param>
    /// <param name="address">The path and query, or an absolute address.</param>
    /// <param name="handler">The name of the form.</param>
    /// <param name="token">The antiforgery token.</param>
    /// <returns>The response.</returns>
    public static async Task<HttpResponseMessage> PostForm(this PipelineTestHost host, string address, string handler, string token) =>
        await host.Send(HttpMethod.Post, address, request => request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["_handler"] = handler,
            ["__RequestVerificationToken"] = token,
        }));

    /// <summary>Gets the page and reads the antiforgery token of its form; the client keeps the cookie that belongs to it.</summary>
    /// <param name="host">The host.</param>
    /// <returns>The token.</returns>
    public static async Task<string> CurrentToken(this PipelineTestHost host)
    {
        using var page = await host.Send(HttpMethod.Get, "/orders");
        var markup = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        return TokenPattern().Match(markup).Groups[1].Value;
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex TokenPattern();
}
