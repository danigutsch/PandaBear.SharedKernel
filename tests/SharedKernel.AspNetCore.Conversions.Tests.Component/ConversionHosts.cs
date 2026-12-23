using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;
using SharedKernel.Testing.Http;
using SharedKernel.Testing.Logging;
using SharedKernel.Testing.Metrics;

namespace SharedKernel.AspNetCore.Conversions.Tests.Component;

/// <summary>Builds hosts with consent and conversions, and visitors whose consent cookie grants chosen categories.</summary>
internal static class ConversionHosts
{
    /// <summary>The API secret of the test Google Analytics connection string.</summary>
    public const string ApiSecret = "TopSecretApiSecret42";

    /// <summary>The access token of the test Meta connection string.</summary>
    public const string AccessToken = "EAATopSecretToken42";

    /// <summary>The dataset id of the test Meta connection string.</summary>
    public const string DatasetId = "1234567890";

    /// <summary>The connection string of the test Google Analytics 4 stream.</summary>
    public const string Ga4Connection = "MeasurementId=G-TEST123456;ApiSecret=" + ApiSecret;

    /// <summary>The connection string of the test Meta dataset.</summary>
    public const string MetaConnection = "DatasetId=" + DatasetId + ";AccessToken=" + AccessToken;

    /// <summary>Builds, without starting, a host with consent, the conversions and the configured targets.</summary>
    /// <param name="handler">Answers every request of both targets.</param>
    /// <param name="meters">The collector of the measurements.</param>
    /// <param name="configure">Further conversion settings.</param>
    /// <param name="logs">The log recorder, or <see langword="null"/>.</param>
    /// <param name="time">The clock, or <see langword="null"/> for the system clock.</param>
    /// <param name="ga4">Whether the Google Analytics connection string is set.</param>
    /// <param name="meta">Whether the Meta connection string is set.</param>
    /// <param name="addTargets">Adds further targets.</param>
    /// <param name="ga4Connection">The Google Analytics connection string.</param>
    /// <param name="configureGa4">Further settings of the Google Analytics target.</param>
    /// <returns>The host.</returns>
    public static IHost Build(
        HttpMessageHandler handler,
        MeterCollector meters,
        Action<ConversionOptions>? configure = null,
        RecordingLoggerProvider? logs = null,
        TimeProvider? time = null,
        bool ga4 = true,
        bool meta = true,
        Action<ConversionBuilder>? addTargets = null,
        string ga4Connection = Ga4Connection,
        Action<Ga4ConversionTargetOptions>? configureGa4 = null)
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true }));
        if (ga4)
        {
            builder.Configuration["ConnectionStrings:ga4"] = ga4Connection;
        }

        if (meta)
        {
            builder.Configuration["ConnectionStrings:meta"] = MetaConnection;
        }

        if (logs is not null)
        {
            builder.Logging.AddProvider(logs);
        }

        builder.Services.AddSingleton<IMeterFactory>(meters);
        if (time is not null)
        {
            builder.Services.AddSingleton(time);
        }

        builder.AddConsent();
        var conversions = builder.AddConversions(configure).AddGa4(configure: configureGa4).AddMeta();
        addTargets?.Invoke(conversions);
        builder.Services.AddHttpClient(Ga4ConversionBuilderExtensions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        builder.Services.AddHttpClient(MetaConversionBuilderExtensions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        return builder.Build();
    }

    /// <summary>Creates a request of the test visitor whose consent cookie grants exactly <paramref name="granted"/>.</summary>
    /// <param name="host">The host, whose catalog the cookie answers.</param>
    /// <param name="granted">The granted categories.</param>
    /// <param name="cookies">Further cookies of the visitor, as <c>name=value</c>.</param>
    /// <returns>The request.</returns>
    public static DefaultHttpContext Visitor(IHost host, ConsentCategory[] granted, params string[] cookies)
    {
        var version = host.Services.GetRequiredService<PrivacyCatalog>().Version;
        var mask = granted.Aggregate(0, static (current, category) => current | (1 << (int)category));
        var context = new DefaultHttpContext { RequestServices = host.Services };
        var consent = $"{ConsentOptions.DefaultCookieName}={version}.{mask}.{TimeProvider.System.GetUtcNow().ToUnixTimeSeconds()}";
        context.Request.Headers.Cookie = string.Join("; ", cookies.Prepend(consent));
        context.Request.Headers.UserAgent = "TestBrowser/1.0";
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.7");
        return context;
    }

    /// <summary>Creates a purchase event of <paramref name="eventId"/>.</summary>
    /// <param name="eventId">The identifier that deduplicates it.</param>
    /// <returns>The event.</returns>
    public static ConversionEvent Purchase(string eventId = "order-1") =>
        new("purchase", eventId, new Uri("https://shop.test/checkout/done?token=abc#top"), TimeProvider.System.GetUtcNow().AddMinutes(-1), 19.90m, "EUR");

    /// <summary>Lists the requests that went to Google Analytics, in order, leaving out those of other targets.</summary>
    /// <param name="handler">The handler that answered every target.</param>
    /// <returns>The requests.</returns>
    public static CapturedHttpRequest[] GoogleRequests(RecordingHttpMessageHandler handler) =>
        [.. handler.Requests.Where(static request => request.Message.RequestUri!.Host.EndsWith("google-analytics.com", StringComparison.Ordinal))];

    /// <summary>Queues the events, then starts and stops the dispatcher, so everything queued is sent.</summary>
    /// <param name="host">The host.</param>
    /// <param name="context">The visitor's request.</param>
    /// <param name="events">The events.</param>
    /// <returns>A task that completes when the dispatcher stopped.</returns>
    public static async Task Deliver(IHost host, HttpContext context, params ConversionEvent[] events)
    {
        var sender = host.Services.GetRequiredService<IConversionSender>();
        foreach (var conversion in events)
        {
            sender.Send(context, conversion);
        }

        var dispatcher = host.Services.GetServices<IHostedService>().OfType<ConversionDispatcher>().ShouldHaveSingleItem();
        await dispatcher.StartAsync(TestContext.Current.CancellationToken);
        await dispatcher.StopAsync(TestContext.Current.CancellationToken);
    }
}
