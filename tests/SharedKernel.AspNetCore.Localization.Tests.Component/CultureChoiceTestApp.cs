using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Localization.Tests.Component;

/// <summary>
/// A site in Portuguese and English, on an in-memory server, whose visitors choose a language with the mapped endpoint. Its page
/// <c>/en/privacy</c> answers with the address of the switch to Portuguese for its own request.
/// </summary>
internal sealed class CultureChoiceTestApp : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly HttpClient _browser;

    private CultureChoiceTestApp(WebApplication app)
    {
        _app = app;
        _browser = app.GetTestClient();
        _browser.BaseAddress = new Uri("https://site.example");
    }

    /// <summary>Gets the privacy catalog of the site.</summary>
    public PrivacyCatalog Catalog => _app.Services.GetRequiredService<PrivacyCatalog>();

    /// <summary>Starts the site.</summary>
    /// <param name="pathBase">The path base the site runs under, or empty.</param>
    /// <returns>The site.</returns>
    public static async Task<CultureChoiceTestApp> Start(string pathBase = "")
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddCultureChoiceCookie();
        var app = builder.Build();
        app.UsePathBase(pathBase);
        app.UseRouting();
        app.MapCultureChoice(LocalizationTestCultures.Supported);
        app.MapGet("/en/privacy", static (HttpRequest request) =>
            CultureChoice.AddressOrHome(LocalizationTestCultures.Pt, request.Path.ToUriComponent() + request.QueryString.ToUriComponent()));
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new CultureChoiceTestApp(app);
    }

    /// <summary>Posts to an address as a browser does.</summary>
    /// <param name="address">The local address.</param>
    /// <param name="fetchSite">The <c>Sec-Fetch-Site</c> header, or <see langword="null"/> for a browser that sends none.</param>
    /// <param name="origin">The <c>Origin</c> header, or <see langword="null"/> for none.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> Post(string address, string? fetchSite = "same-origin", string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(address, UriKind.Relative));
        if (fetchSite is not null)
        {
            request.Headers.Add("Sec-Fetch-Site", fetchSite);
        }

        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        return await _browser.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Visits an address.</summary>
    /// <param name="address">The local address.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> Get(string address) =>
        await _browser.GetAsync(new Uri(address, UriKind.Relative), TestContext.Current.CancellationToken);

    /// <summary>Visits the page <c>/en/privacy</c> with a query that reaches the site as it is, where <see cref="Get" /> would escape it.</summary>
    /// <param name="query">The raw query, with its <c>?</c>.</param>
    /// <returns>The answered request.</returns>
    public async Task<HttpContext> GetPrivacyPage(string query) =>
        await _app.GetTestServer().SendAsync(
            context =>
            {
                context.Request.Method = HttpMethods.Get;
                context.Request.Path = "/en/privacy";
                context.Request.QueryString = new QueryString(query);
            },
            TestContext.Current.CancellationToken);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _browser.Dispose();
        await _app.DisposeAsync();
    }
}
