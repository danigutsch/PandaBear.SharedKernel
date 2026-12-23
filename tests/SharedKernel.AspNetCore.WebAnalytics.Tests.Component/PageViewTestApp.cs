using System.Diagnostics.Metrics;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.Privacy;
using SharedKernel.Testing.Logging;
using SharedKernel.Testing.Metrics;

namespace SharedKernel.AspNetCore.WebAnalytics.Tests.Component;

/// <summary>
/// A site on a test server that records page views into a fake Umami and any further targets: every path answers an HTML page, except
/// <c>/site.css</c> (a stylesheet), <c>/missing</c> (404) and <c>/moved</c> (302), and <c>POST /form</c> answers an HTML page too.
/// </summary>
internal sealed class PageViewTestApp : IAsyncDisposable
{
    /// <summary>The page every HTML route answers.</summary>
    public const string PageHtml = "<!doctype html><html lang=\"pt\"><title>Viagens</title><h1>Viagens</h1></html>";

    private readonly WebApplication _app;

    private PageViewTestApp(WebApplication app, RecordingLoggerProvider logs, MeterCollector meters)
    {
        _app = app;
        Logs = logs;
        Meters = meters;
    }

    /// <summary>Gets the log entries of the page views and of their HTTP client, at every level.</summary>
    public RecordingLoggerProvider Logs { get; }

    /// <summary>Gets the measurements of the site.</summary>
    public MeterCollector Meters { get; }

    /// <summary>Gets the services of the site.</summary>
    public IServiceProvider Services => _app.Services;

    /// <summary>Starts the site.</summary>
    /// <param name="umami">The fake Umami that receives the page views.</param>
    /// <param name="connectionString">The Umami connection string, or <see langword="null"/> for none.</param>
    /// <param name="configure">Further page-view settings.</param>
    /// <param name="configureUmami">Further Umami target settings.</param>
    /// <param name="addTargets">Adds further targets.</param>
    /// <param name="visitorAddress">The address every request comes from, or <see langword="null"/> for <see cref="PageContexts.VisitorAddress"/>.</param>
    /// <param name="configureHost">Adds what the site has besides page views, such as consent.</param>
    /// <returns>The started site.</returns>
    public static async Task<PageViewTestApp> Start(
        HttpMessageHandler umami,
        string? connectionString,
        Action<PageViewOptions>? configure = null,
        Action<UmamiPageViewTargetOptions>? configureUmami = null,
        Action<PageViewBuilder>? addTargets = null,
        IPAddress? visitorAddress = null,
        Action<WebApplicationBuilder>? configureHost = null)
    {
        var logs = new RecordingLoggerProvider();
        var meters = new MeterCollector(WebAnalyticsTelemetry.MeterName);
        var builder = TestWebHosts.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);
        builder.Logging.SetMinimumLevel(LogLevel.None);
        builder.Logging.AddFilter("SharedKernel", LogLevel.Trace);
        builder.Logging.AddFilter("System.Net.Http.HttpClient", LogLevel.Trace);
        builder.Configuration[UmamiConnections.Key] = connectionString;
        builder.Services.AddSingleton<IMeterFactory>(meters);
        configureHost?.Invoke(builder);
        var pageViews = builder.AddPageViews(configure).AddUmami(configure: configureUmami);
        addTargets?.Invoke(pageViews);
        builder.Services.AddHttpClient(UmamiPageViewBuilderExtensions.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => umami);

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Connection.RemoteIpAddress = visitorAddress ?? PageContexts.VisitorAddress;
            await next(context);
        });
        app.UsePageViews();
        app.MapGet("/site.css", () => TypedResults.Text("body { color: black; }", "text/css"));
        app.MapGet("/missing", () => TypedResults.NotFound());
        app.MapGet("/moved", () => TypedResults.Redirect("/pt"));
        app.MapPost("/form", () => TypedResults.Content(PageHtml, "text/html"));
        app.MapGet("/{**path}", () => TypedResults.Content(PageHtml, "text/html"));
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new PageViewTestApp(app, logs, meters);
    }

    /// <summary>Requests a path as the visitor's browser.</summary>
    /// <param name="method">The method.</param>
    /// <param name="path">The path and query.</param>
    /// <param name="headers">Further request headers.</param>
    /// <returns>The answer.</returns>
    public async Task<HttpResponseMessage> Visit(HttpMethod method, string path, params (string Name, string Value)[] headers)
    {
        using var client = _app.GetTestClient();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.TryAddWithoutValidation("User-Agent", PageContexts.VisitorAgent);
        foreach (var (name, value) in headers)
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    /// <summary>Creates the <c>Cookie</c> header of a visitor whose consent cookie grants exactly <paramref name="granted"/> for the site's catalog.</summary>
    /// <param name="granted">The granted categories.</param>
    /// <returns>The header, for <see cref="Visit"/>.</returns>
    public (string Name, string Value) ConsentCookie(params ConsentCategory[] granted)
    {
        var version = Services.GetRequiredService<PrivacyCatalog>().Version;
        var mask = granted.Aggregate(0, static (current, category) => current | (1 << (int)category));
        return ("Cookie", $"{ConsentOptions.DefaultCookieName}={version}.{mask}.{TimeProvider.System.GetUtcNow().ToUnixTimeSeconds()}");
    }

    /// <summary>Stops the site, which first sends what is still queued.</summary>
    /// <returns>A task that completes when the site has stopped.</returns>
    public async Task Stop() => await _app.StopAsync(TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        Logs.Dispose();
        Meters.Dispose();
    }
}
