using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharedKernel.Scheduling;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Background service that polls the outbox relay at the configured interval.
/// </summary>
/// <param name="relay">Relay that publishes pending messages.</param>
/// <param name="logger">Logger for the polling loop.</param>
/// <param name="options">Monitor that supplies the per-context relay options.</param>
/// <param name="environment">The host environment, or <see langword="null" /> for a container without a host.</param>
internal sealed class IntegrationEventOutboxRelayHostedService<TContext>(
    EfIntegrationEventOutboxRelay<TContext> relay,
    ILogger<IntegrationEventOutboxRelayHostedService<TContext>> logger,
    IOptionsMonitor<IntegrationEventOutboxRelayOptions> options,
    IHostEnvironment? environment = null)
    : PollingBackgroundService(
        logger,
        $"integration-event-outbox-relay:{typeof(TContext).Name}",
        options.Get(IntegrationEventOptionsNames.Relay<TContext>()).PollInterval)
    where TContext : DbContext
{
    /// <summary>Polls only when the options allow background publication and the process is not the OpenAPI document generator.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (options.Get(IntegrationEventOptionsNames.Relay<TContext>()).PublishInBackground
            && IntegrationEventBackgroundDelivery.IsAllowed(environment))
        {
            await base.ExecuteAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    protected override async ValueTask<int> ExecuteBatch(CancellationToken stoppingToken) =>
        await relay.PublishPending(stoppingToken).ConfigureAwait(false);
}
