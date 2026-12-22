using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.AspNetCore;
using SharedKernel.AspNetCore.RateLimiting;
using SharedKernel.Results;

namespace SharedKernel.Branding.AspNetCore.Tests.Unit;

/// <summary>Hosts the Branding endpoints on a test server with an in-memory store and a fake logo intake.</summary>
internal sealed class BrandingTestHost : IAsyncDisposable
{
    /// <summary>Fonts fixture value.</summary>
    public static readonly string[] Fonts = ["Georgia", "system-ui"];

    private readonly WebApplication app;

    private BrandingTestHost(WebApplication app, InMemoryBrandingStore store, FakeLogoIntake intake)
    {
        this.app = app;
        Store = store;
        Intake = intake;
        Client = app.GetTestClient();
    }

    /// <summary>Gets the store the tests observe.</summary>
    public InMemoryBrandingStore Store { get; }

    /// <summary>Gets the intake the tests observe.</summary>
    public FakeLogoIntake Intake { get; }

    /// <summary>Gets the client the tests observe.</summary>
    public HttpClient Client { get; }

    /// <summary>Put for the tests.</summary>
    public static HttpRequestMessage Put(string path, HttpContent content, string? ifMatch)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, new Uri(path, UriKind.Relative)) { Content = content };
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", ifMatch);
        }

        return request;
    }

    /// <summary>Defaults for the tests.</summary>
    public static BrandingSettingsDto Defaults() => new()
    {
        BrandName = "Default",
        PrimaryColor = "#112233",
        AccentColor = "#445566",
        BackgroundColor = "#FFFFFF",
        TextColor = "#000000",
        HeadingFontFamily = "Georgia",
        BodyFontFamily = "system-ui",
    };

    /// <summary>Start for the tests.</summary>
    public static async Task<BrandingTestHost> Start(Func<BrandingSettingsDto, Result>? additionalValidation = null, bool withRevision = true)
    {
        var store = new InMemoryBrandingStore();
        if (withRevision)
        {
            store.Current = new BrandingSettingsSnapshot(BrandingSettings.Create(Defaults(), Fonts).Value, InMemoryBrandingStore.Epoch, 1);
        }

        var intake = new FakeLogoIntake();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Security:ForwardedHeaders:DirectClientConnections"] = "true";
        builder.Services.AddAuthorization(authorization =>
        {
            authorization.AddPolicy("read", policy => policy.RequireAssertion(static _ => true));
            authorization.AddPolicy("write", policy => policy.RequireAssertion(static _ => true));
        });
        builder.AddConfiguredTrustedForwardedHeaders();
        builder.Services.AddOutputCache();
        builder.Services.AddSharedFixedWindowRateLimiting();
        builder.Services.AddRequestTimeouts();
        builder.Services.AddSingleton<IBrandingSettingsStore>(store);
        builder.Services.AddSingleton<IBrandingSettingsRevisionStore>(store);
        builder.Services.AddSingleton<IBrandingLogoIntake>(intake);
        var options = new BrandingEndpointOptions
        {
            AllowedFontFamilies = Fonts,
            DefaultSettings = Defaults(),
            ReadPolicy = "read",
            WritePolicy = "write",
        };
        if (additionalValidation is not null)
        {
            options.AdditionalValidation = additionalValidation;
        }

        builder.Services.AddBrandingHttp(new ConfigurationBuilder().Build(), options);
        // WHY: The intake the module registers needs a malware scanner; the test replaces it.
        builder.Services.AddSingleton<IBrandingLogoIntake>(intake);
        var app = builder.Build();
        app.UseRouting();
        app.UseCors();
        app.UseRateLimiter();
        app.UseAuthorization();
        app.UseOutputCache();
        app.UseRequestTimeouts();
        app.MapBrandingEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new BrandingTestHost(app, store, intake);
    }

    /// <summary>Current tag for the tests.</summary>
    public string CurrentTag() => BrandingEntityTags.Format(Store.Current!.SourceEpoch, Store.Current.SourceRevision);

    /// <summary>Dispose async for the tests.</summary>
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.DisposeAsync();
    }
}
