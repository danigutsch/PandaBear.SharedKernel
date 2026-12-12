using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharedKernel.Scheduling;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Background service that polls the transport consumer at the configured interval.
/// </summary>
/// <param name="consumer">Consumer that handles pending messages.</param>
/// <param name="logger">Logger for the polling loop.</param>
/// <param name="options">Monitor that supplies the per-context consumer options.</param>
/// <param name="environment">The host environment, or <see langword="null" /> for a container without a host.</param>
internal sealed class PostgreSqlIntegrationEventTransportConsumerHostedService<TContext>(
    PostgreSqlIntegrationEventTransportConsumer<TContext> consumer,
    ILogger<PostgreSqlIntegrationEventTransportConsumerHostedService<TContext>> logger,
    IOptionsMonitor<IntegrationEventOutboxRelayOptions> options,
    IHostEnvironment? environment = null)
    : PollingBackgroundService(
        logger,
        $"integration-event-transport-consumer:{typeof(TContext).Name}",
        options.Get(IntegrationEventOptionsNames.Consumer<TContext>()).PollInterval)
    where TContext : DbContext
{
    /// <summary>Polls unless the process is the OpenAPI document generator.</summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (IntegrationEventBackgroundDelivery.IsAllowed(environment))
        {
            await base.ExecuteAsync(stoppingToken).ConfigureAwait(false);
        }
    }

    protected override async ValueTask<int> ExecuteBatch(CancellationToken stoppingToken) =>
        await consumer.ConsumePending(stoppingToken).ConfigureAwait(false);
}
