using System.Diagnostics.Metrics;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using SharedKernel.Privacy;
using SharedKernel.Testing.Logging;
using SharedKernel.Testing.Metrics;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>
/// A site on a test server with consent: <c>/state</c> prints the consent state, <c>/token</c> hands out an antiforgery token,
/// <c>/set/{name}</c> sets a cookie with the value <see cref="CookieValue"/>, <c>/page</c> answers plain text, <c>/record</c> prints the
/// record id of the consent state, and <c>/varied</c> answers a text that it marks as varying by consent.
/// </summary>
internal sealed class ConsentTestApp : IAsyncDisposable
{
    /// <summary>The value of every cookie that <c>/set/{name}</c> sets, which must never reach a log.</summary>
    public const string CookieValue = "visitor-secret-value";

    private readonly WebApplication _app;

    private ConsentTestApp(WebApplication app, RecordingLoggerProvider logs, MeterCollector meters)
    {
        _app = app;
        Logs = logs;
        Meters = meters;
    }

    /// <summary>Gets the log entries of the site, at every level.</summary>
    public RecordingLoggerProvider Logs { get; }

    /// <summary>Gets the measurements of the site.</summary>
    public MeterCollector Meters { get; }

    /// <summary>Gets the services of the site.</summary>
    public IServiceProvider Services => _app.Services;

    /// <summary>Starts the site.</summary>
    /// <param name="environment">The environment name.</param>
    /// <param name="declarations">The declarations of the active features besides consent.</param>
    /// <param name="configure">Consent settings.</param>
    /// <param name="register">More registrations, such as a consent record store or a clock.</param>
    /// <returns>The started site.</returns>
    public static async Task<ConsentTestApp> Start(
        string environment = "Production",
        IEnumerable<ProcessingDeclaration>? declarations = null,
        Action<ConsentOptions>? configure = null,
        Action<IServiceCollection>? register = null)
    {
        var app = Build(environment, declarations, configure, out var logs, out var meters, register);
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new ConsentTestApp(app, logs, meters);
    }

    /// <summary>Builds, without starting, a site.</summary>
    /// <param name="environment">The environment name.</param>
    /// <param name="declarations">The declarations of the active features besides consent.</param>
    /// <param name="configure">Consent settings.</param>
    /// <param name="logs">The log recorder.</param>
    /// <param name="meters">The meter collector.</param>
    /// <param name="register">More registrations, such as a consent record store or a clock.</param>
    /// <returns>The site.</returns>
    public static WebApplication Build(
        string environment,
        IEnumerable<ProcessingDeclaration>? declarations,
        Action<ConsentOptions>? configure,
        out RecordingLoggerProvider logs,
        out MeterCollector meters,
        Action<IServiceCollection>? register = null)
    {
        logs = new RecordingLoggerProvider();
        meters = new MeterCollector(ConsentTelemetry.MeterName);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environment,
            Args = ["--hostBuilder:reloadConfigOnChange=false"],
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(logs);
        builder.Logging.SetMinimumLevel(LogLevel.None);
        builder.Logging.AddFilter("SharedKernel", LogLevel.Trace);
        builder.Services.AddSingleton<IMeterFactory>(meters);
        foreach (var declaration in declarations ?? [])
        {
            builder.Services.AddProcessingDeclaration(declaration);
        }

        register?.Invoke(builder.Services);
        builder.AddConsent(configure);
        var app = builder.Build();
        app.UseConsent();
        app.MapConsent();
        app.MapGet("/page", () => "page");
        app.MapGet("/state", (HttpContext context, IConsentAccessor consent) =>
        {
            var state = consent.GetState(context);
            return $"needed={state.IsDecisionNeeded};signal={state.PrivacySignalDenied};granted={string.Join(',', state.GrantedCategories)};decided={state.DecidedAt is not null}";
        });
        app.MapGet("/record", (HttpContext context, IConsentAccessor consent) => consent.GetState(context).RecordId ?? "none");
        app.MapGet("/varied", (HttpContext context, string? vary) =>
        {
            if (vary is not null)
            {
                context.Response.Headers.Vary = vary;
            }

            context.VaryByConsent();
            return "varied";
        });
        app.MapGet("/varied-late", async (HttpContext context) =>
        {
            await context.Response.StartAsync(context.RequestAborted);
            context.VaryByConsent();
            await context.Response.WriteAsync("late", context.RequestAborted);
        });
        app.MapGet("/token", (HttpContext context, IAntiforgery antiforgery) => antiforgery.GetAndStoreTokens(context).RequestToken);
        app.MapGet("/mixed", (HttpContext context) =>
        {
            context.Response.Cookies.Append(TestFeatures.ThemeCookie, CookieValue);
            context.Response.Cookies.Append(TestFeatures.SessionCookie, CookieValue);
            return "mixed";
        });
        app.MapGet("/streamed", async (HttpContext context) =>
        {
            context.Response.Cookies.Append(TestFeatures.ThemeCookie, CookieValue);
            await context.Response.StartAsync(context.RequestAborted);
            await context.Response.WriteAsync("streamed", context.RequestAborted);
        });
        app.MapGet("/raw", (HttpContext context, string header) =>
        {
            context.Response.Headers.Append("Set-Cookie", header);
            return "raw";
        });
        app.MapGet("/set/{name}", (HttpContext context, string name) =>
        {
            context.Response.Cookies.Append(name, CookieValue);
            return "set";
        });
        return app;
    }

    /// <summary>Builds and starts a site whose settings or declarations are wrong, so the failure surfaces, then disposes it.</summary>
    /// <param name="declarations">The declarations of the active features besides consent.</param>
    /// <param name="configure">Consent settings.</param>
    /// <returns>A task that completes if the site started.</returns>
    public static async Task StartFailing(IEnumerable<ProcessingDeclaration>? declarations, Action<ConsentOptions>? configure)
    {
        var app = Build("Production", declarations, configure, out var logs, out var meters);
        await using (app.ConfigureAwait(false))
        {
            using (logs)
            using (meters)
            {
                await app.StartAsync(TestContext.Current.CancellationToken);
            }
        }
    }

    /// <summary>Starts a visitor with an empty cookie jar.</summary>
    /// <param name="headers">Request headers that every request of the visitor carries.</param>
    /// <returns>The visitor.</returns>
    public Visitor Visit(params (string Name, string Value)[] headers) => new(_app.GetTestClient(), headers);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _app.DisposeAsync();
        Logs.Dispose();
        Meters.Dispose();
    }
}
