using System.Globalization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SharedKernel.AspNetCore.Authentication.Bff;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.AspNetCore.Conversions;
using SharedKernel.AspNetCore.Localization;
using SharedKernel.AspNetCore.WebAnalytics;
using SharedKernel.Privacy;

namespace SharedKernel.Blazor.Consent.Tests.Unit;

/// <summary>A site with consent and the tags registered as an application would, whose components render in a bUnit context.</summary>
internal sealed class ConsentSite : IDisposable
{
    private readonly IHost _host;

    private ConsentSite(IHost host) => _host = host;

    /// <summary>Gets the catalog of the site.</summary>
    public PrivacyCatalog Catalog => _host.Services.GetRequiredService<PrivacyCatalog>();

    /// <summary>Builds a site.</summary>
    /// <param name="declarations">The declarations of the features that need consent.</param>
    /// <param name="register">More registrations, such as the tags.</param>
    /// <param name="configure">Consent settings.</param>
    /// <returns>The site.</returns>
    public static ConsentSite Create(IEnumerable<ProcessingDeclaration>? declarations = null, Action<IServiceCollection>? register = null, Action<ConsentOptions>? configure = null)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.AddConsent(configure);
        foreach (var declaration in declarations ?? [])
        {
            builder.Services.AddProcessingDeclaration(declaration);
        }

        register?.Invoke(builder.Services);
        return new ConsentSite(builder.Build());
    }

    /// <summary>Builds a site with the Google tag registered with a valid measurement id.</summary>
    /// <param name="configure">More settings of the tag, or <see langword="null" />.</param>
    /// <param name="declarations">The declarations of the other features.</param>
    /// <returns>The site.</returns>
    public static ConsentSite WithGoogleTag(Action<GoogleTagOptions>? configure = null, params ProcessingDeclaration[] declarations) =>
        Create(declarations, services => services.AddGoogleTag(options =>
        {
            options.MeasurementId = "G-ABC123XYZ9";
            configure?.Invoke(options);
        }));

    /// <summary>Builds a site with the Meta Pixel registered with a valid pixel id and a marketing feature.</summary>
    /// <returns>The site.</returns>
    public static ConsentSite WithMetaPixel() =>
        Create([Features.Marketing], services => services.AddMetaPixel(options => options.PixelId = "1234567890"));

    /// <summary>Builds a site that uses every feature whose declaration a package of this repository registers.</summary>
    /// <param name="declarations">The declarations of the application's own features.</param>
    /// <returns>The site.</returns>
    public static ConsentSite WithEveryBuiltInFeature(params ProcessingDeclaration[] declarations)
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration["ConnectionStrings:umami"] = "Endpoint=https://umami.example;WebsiteId=5f0f3d7e-6d0c-4c0e-9d53-0e4d3b7a1c11";
        builder.Configuration["ConnectionStrings:ga4"] = "MeasurementId=G-TEST123456;ApiSecret=secret";
        builder.Configuration["ConnectionStrings:meta"] = "DatasetId=1234567890;AccessToken=token";
        builder.AddConsent();
        builder.Services.AddCultureChoiceCookie();
        builder.Services.AddUserTokenManagement();
        builder.Services.AddGoogleTag(options =>
        {
            options.MeasurementId = "G-ABC123XYZ9";
            options.AdvertisingSignals = true;
        });
        builder.Services.AddMetaPixel(options => options.PixelId = "1234567890");
        builder.AddPageViews().AddUmami(configure: options =>
        {
            options.RequireConsent = true;
            options.Retention = TimeSpan.FromDays(396);
        });
        builder.AddConversions().AddGa4().AddMeta();
        foreach (var declaration in declarations)
        {
            builder.Services.AddProcessingDeclaration(declaration);
        }

        return new ConsentSite(builder.Build());
    }

    /// <summary>Resolves a service of the site.</summary>
    /// <typeparam name="T">The service.</typeparam>
    /// <returns>The service.</returns>
    public T Get<T>()
        where T : notnull => _host.Services.GetRequiredService<T>();

    /// <summary>Makes the services of the site available to the components of a bUnit context.</summary>
    /// <param name="context">The context.</param>
    public void Install(BunitContext context)
    {
        var services = _host.Services;
        context.Services.AddSingleton(services.GetRequiredService<IConsentAccessor>());
        context.Services.AddSingleton(Catalog);
        context.Services.AddSingleton(services.GetRequiredService<IOptions<ConsentOptions>>());
        context.Services.AddSingleton(services.GetRequiredService<IOptions<GoogleTagOptions>>());
        context.Services.AddSingleton(services.GetRequiredService<IOptions<MetaPixelOptions>>());
        context.Services.AddSingleton<AntiforgeryStateProvider, FixedAntiforgery>();
    }

    /// <summary>Makes a request of a visitor.</summary>
    /// <param name="path">The path.</param>
    /// <param name="query">The query string with its <c>?</c>, or empty.</param>
    /// <param name="pathBase">The path base.</param>
    /// <param name="granted">The categories the visitor consented to, or <see langword="null" /> for no decision.</param>
    /// <param name="headers">Request headers.</param>
    /// <returns>The request context.</returns>
    public DefaultHttpContext Visit(string path = "/tours", string query = "", string pathBase = "", ConsentCategory[]? granted = null, params (string Name, string Value)[] headers)
    {
        var context = new DefaultHttpContext { RequestServices = _host.Services };
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        context.Request.PathBase = pathBase;
        if (granted is not null)
        {
            var mask = granted.Aggregate(0, static (current, category) => current | (1 << (int)category));
            context.Request.Headers.Cookie = string.Create(CultureInfo.InvariantCulture, $"{ConsentOptions.DefaultCookieName}={Catalog.Version}.{mask}.1770000000");
        }

        foreach (var (name, value) in headers)
        {
            context.Request.Headers[name] = value;
        }

        return context;
    }

    /// <inheritdoc />
    public void Dispose() => _host.Dispose();

    /// <summary>The antiforgery state of a page whose token is always the same.</summary>
    private sealed class FixedAntiforgery : AntiforgeryStateProvider
    {
        /// <inheritdoc />
        public override AntiforgeryRequestToken? GetAntiforgeryToken() => new("request-token", "__RequestVerificationToken");
    }
}
