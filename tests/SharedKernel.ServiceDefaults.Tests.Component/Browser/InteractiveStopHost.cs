using System.Diagnostics;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace SharedKernel.ServiceDefaults.Tests.Component.Browser;

/// <summary>
/// A loopback Kestrel host of <see cref="InteractiveDocument"/> with the service defaults, as an application with an Interactive Server
/// page is built, that measures how long it takes to stop.
/// </summary>
internal sealed class InteractiveStopHost : IAsyncDisposable
{
    /// <summary>How long the host waits for its server to stop before it aborts the open connections.</summary>
    public static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(12);

    private static readonly TimeSpan StoppingWork = TimeSpan.FromMilliseconds(200);

    private readonly WebApplication _app;

    private InteractiveStopHost(WebApplication app) => _app = app;

    /// <summary>Gets the address of the page.</summary>
    public Uri Page => new(_app.Urls.Single() + "/");

    /// <summary>Starts a host.</summary>
    /// <param name="refusal">What the host refuses once it is stopping.</param>
    /// <returns>The started host.</returns>
    public static async Task<InteractiveStopHost> Start(StoppingRefusal refusal)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = Environments.Development });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Configuration[DefaultsApplication.OtlpEndpointKey] = string.Empty;
        builder.Host.ConfigureHostOptions(static options => options.ShutdownTimeout = ShutdownTimeout);
        builder.AddApplicationDefaults(options => options.RefusalWhileStopping = refusal);
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        var app = builder.Build();

        // WHY: Stopping callbacks run last registered first. This one is registered before the endpoints are mapped, so it runs after
        // the framework has closed the circuit's connection and before the server stops listening: the time in which the browser
        // reconnects. Real hosts spend it in their own stopping callbacks.
        app.Lifetime.ApplicationStopping.Register(static () => Thread.Sleep(StoppingWork));
        app.UseAntiforgery();
        app.MapStaticAssets();
        app.MapRazorComponents<InteractiveDocument>().AddInteractiveServerRenderMode();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return new InteractiveStopHost(app);
    }

    /// <summary>Stops the host.</summary>
    /// <returns>How long the stop took.</returns>
    public async Task<TimeSpan> Stop()
    {
        var watch = Stopwatch.StartNew();
        await _app.StopAsync(CancellationToken.None);
        return watch.Elapsed;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}
