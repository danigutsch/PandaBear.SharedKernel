using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;

namespace SharedKernel.IntegrationTesting;

/// <summary>
/// Simulates one AppHost run without orchestration: <see cref="Start"/> publishes the <see cref="BeforeStartEvent"/> with the builder's
/// services, and <see cref="Stop"/> raises the host's <see cref="IHostApplicationLifetime.ApplicationStopped"/>.
/// </summary>
public sealed class AppHostRun : IAsyncDisposable
{
    private readonly ServiceProvider provider;

    private AppHostRun(ServiceProvider provider) => this.provider = provider;

    /// <summary>Builds the service provider and publishes the before-start event.</summary>
    /// <param name="builder">The application builder whose subscribers receive the event.</param>
    /// <param name="ct">A cancellation token.</param>
    /// <returns>The started run.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    /// <remarks>Aspire names containers during the event and requires the paths of its orchestrator for that; nothing at these paths is started.</remarks>
    public static async Task<AppHostRun> Start(IDistributedApplicationBuilder builder, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Configuration["DcpPublisher:CliPath"] ??= "not-started";
        builder.Configuration["DcpPublisher:DashboardPath"] ??= "not-started";
        var provider = builder.Services.BuildServiceProvider();
        var model = new DistributedApplicationModel(builder.Resources);
        await builder.Eventing.PublishAsync(new BeforeStartEvent(provider, model), ct).ConfigureAwait(false);
        return new AppHostRun(provider);
    }

    /// <summary>Signals that the host has stopped, which runs the <see cref="IHostApplicationLifetime.ApplicationStopped"/> callbacks.</summary>
    public void Stop() => ((ApplicationLifetime)provider.GetRequiredService<IHostApplicationLifetime>()).NotifyStopped();

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await provider.DisposeAsync().ConfigureAwait(false);
}
