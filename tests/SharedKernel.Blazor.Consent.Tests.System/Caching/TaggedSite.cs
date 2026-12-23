using System.Globalization;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.HttpCaching.AspNetCore;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.System.Caching;

/// <summary>
/// A loopback host of <see cref="TaggedDocument" /> behind <c>UseDefaultPublicCaching</c>, as an application with anonymous pages would
/// run it: consent, the default public cache header, antiforgery and the statically rendered page.
/// </summary>
internal sealed class TaggedSite : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly HttpClient _client;

    private TaggedSite(WebApplication app)
    {
        _app = app;
        _client = new HttpClient { BaseAddress = new Uri(app.Urls.Single() + "/") };
    }

    private string Decision(params ConsentCategory[] granted)
    {
        var mask = granted.Aggregate(0, static (current, category) => current | (1 << (int)category));
        var version = _app.Services.GetRequiredService<PrivacyCatalog>().Version;
        return string.Create(CultureInfo.InvariantCulture, $"{ConsentOptions.DefaultCookieName}={version}.{mask}.1770000000");
    }

    /// <summary>Starts a site whose Google tag and Meta Pixel are active, so its catalog needs consent.</summary>
    /// <returns>The started site.</returns>
    public static async Task<TaggedSite> WithActiveTags() =>
        await Start(static services =>
        {
            services.AddGoogleTag(static options => options.MeasurementId = "G-ABC123XYZ9");
            services.AddMetaPixel(static options => options.PixelId = "1234567890");
        });

    /// <summary>Starts a site whose tags have no id, so nothing in its catalog needs consent.</summary>
    /// <returns>The started site.</returns>
    public static async Task<TaggedSite> WithoutActiveTags() =>
        await Start(static services =>
        {
            services.AddGoogleTag(static _ => { });
            services.AddMetaPixel(static _ => { });
        });

    /// <summary>Requests the page as a visitor who consented to some categories.</summary>
    /// <param name="granted">The categories of the visitor's decision.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> GetAsDecided(params ConsentCategory[] granted) => await Get(Decision(granted));

    /// <summary>Requests the page as a visitor who holds the given cookies.</summary>
    /// <param name="cookies">The <c>Cookie</c> header, or <see langword="null" /> for none.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> Get(string? cookies = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _client.BaseAddress);
        if (cookies is not null)
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookies);
        }

        return await _client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    private static async Task<TaggedSite> Start(Action<IServiceCollection> register)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.AddConsent();
        register(builder.Services);
        builder.Services.AddRazorComponents();
        var app = builder.Build();
        app.UseConsent();
        app.UseDefaultPublicCaching(TimeSpan.FromSeconds(60));
        app.UseAntiforgery();
        app.MapConsent();
        app.MapRazorComponents<TaggedDocument>();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new TaggedSite(app);
    }
}
