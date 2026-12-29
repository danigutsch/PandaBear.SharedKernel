using Microsoft.Extensions.DependencyInjection.Extensions;
using SharedKernel.ChangeSignals;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>A loopback host of <see cref="LivePage"/> with change signals of this process, the page of the live refresh browser tests.</summary>
internal sealed class LiveHost : IAsyncDisposable
{
    private readonly WebApplication _app;

    private LiveHost(WebApplication app) => _app = app;

    /// <summary>Gets the address of the page.</summary>
    public Uri Page => new(_app.Urls.Single() + LivePage.Path);

    /// <summary>Gets the data of the page.</summary>
    public LiveNotes Notes => _app.Services.GetRequiredService<LiveNotes>();

    /// <summary>Gets the change signals, which count the subscriptions of the islands and the signals they handled.</summary>
    public ObservedChangeSignals Signals => _app.Services.GetRequiredService<ObservedChangeSignals>();

    /// <summary>Starts a host.</summary>
    /// <returns>The started host.</returns>
    public static async Task<LiveHost> Start()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddInMemoryChangeSignals([LiveNotes.Channel]);
        builder.Services.AddSingleton(provider => new ObservedChangeSignals(provider.GetRequiredService<ChangeSignalHub>()));
        builder.Services.AddSingleton<IChangeSignals>(provider => provider.GetRequiredService<ObservedChangeSignals>());
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<LiveNotes>();
        builder.Services.AddRazorComponents().AddInteractiveServerComponents();
        var app = builder.Build();
        app.UseAntiforgery();
        app.MapStaticAssets();
        app.MapRazorComponents<LivePage>().AddInteractiveServerRenderMode();
        await app.StartAsync();
        return new LiveHost(app);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Notes.Release();
        await _app.DisposeAsync();
    }
}
