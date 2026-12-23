using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.System.Browser;

/// <summary>
/// A loopback host of <see cref="ConsentDocument" /> with consent registered as an application would: a catalog with an analytics and a
/// marketing feature, <c>UseConsent</c> and <c>MapConsent</c>. It renders statically, with no script, as the package promises.
/// </summary>
public sealed class ConsentHost : IAsyncLifetime
{
    private WebApplication? _app;

    /// <summary>Gets the address of the host.</summary>
    public Uri BaseUri => new(_app?.Urls.Single() + "/");

    /// <inheritdoc />
    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.AddConsent();
        builder.Services.AddProcessingDeclaration(new ProcessingDeclaration(
            "Statistics",
            "Counts visits.",
            ConsentCategory.Analytics,
            [new CookieDeclaration("_ga", "Tells visits apart.", ConsentCategory.Analytics, TimeSpan.FromDays(400))],
            dataFlow: new DataFlowDeclaration(
                ["page path", "browser"],
                new ProcessorDeclaration("Stats Inc.", "Brazil", selfHosted: false, new Uri("https://stats.example/privacy")),
                TimeSpan.FromHours(2))));
        builder.Services.AddProcessingDeclaration(new ProcessingDeclaration(
            "Ads",
            "Shows advertisements.",
            ConsentCategory.Marketing,
            [new CookieDeclaration("_ads", "Remembers advertisements.", ConsentCategory.Marketing, TimeSpan.FromDays(90), firstParty: false)]));
        builder.Services.AddRazorComponents();
        _app = builder.Build();
        _app.UseConsent();
        _app.UseAntiforgery();
        _app.MapStaticAssets();
        _app.MapConsent();
        _app.MapRazorComponents<ConsentDocument>();
        await _app.StartAsync();
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }
}
