using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharedKernel.Scheduling;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Publishes pending integration-event outbox messages through a transport-neutral envelope publisher.
/// </summary>
/// <typeparam name="TContext">The DbContext type that owns the outbox table.</typeparam>
/// <param name="scopeFactory">Factory for the per-batch service scope.</param>
/// <param name="timeProvider">Clock for claim and retry times.</param>
/// <param name="options">Monitor that supplies the per-context relay options.</param>
/// <param name="logger">Logger that receives each failed publication, with its exception only when the options allow its message.</param>
internal sealed partial class EfIntegrationEventOutboxRelay<TContext>(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptionsMonitor<IntegrationEventOutboxRelayOptions> options,
    ILogger<EfIntegrationEventOutboxRelay<TContext>> logger)
    where TContext : DbContext
{
    private static readonly TimeSpan BaseRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromSeconds(256);

    /// <summary>Attempts one batch sized by the context's configured relay options and returns how many messages it attempted.</summary>
    /// <remarks>
    /// The count includes failed attempts, each of which is logged and scheduled for a retry. A drain continues until a batch attempts
    /// nothing, so a batch that only fails does not hold back the messages behind it.
    /// </remarks>
    public async ValueTask<int> PublishPending(CancellationToken ct) =>
        await PublishPending(options.Get(IntegrationEventOptionsNames.Relay<TContext>()).BatchSize, ct).ConfigureAwait(false);

    /// <summary>Claims up to <paramref name="batchSize" /> due messages, attempts to publish each, and returns how many it attempted, failures included.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="batchSize"/> is zero or negative.</exception>
    public async ValueTask<int> PublishPending(int batchSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var scope = scopeFactory.CreateAsyncScope();
        await using var scopeDisposal = scope.ConfigureAwait(false);
        var dbContext = scope.ServiceProvider.GetRequiredService<TContext>();
        var publisher = scope.ServiceProvider.GetKeyedService<IEventEnvelopePublisher>(typeof(TContext))
            ?? scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();
        var claimStrategy = scope.ServiceProvider.GetRequiredService<IIntegrationEventOutboxClaimStrategy<TContext>>();
        var relayOptions = options.Get(IntegrationEventOptionsNames.Relay<TContext>());
        var now = timeProvider.GetUtcNow();
        var claimedBy = Guid.CreateVersion7().ToString("N");
        var claimedUntil = now.Add(relayOptions.ClaimLeaseDuration);
        var messages = await claimStrategy.ClaimPending(dbContext, batchSize, now, claimedBy, claimedUntil, ct)
            .ConfigureAwait(false);

        if (messages.Length == 0)
        {
            return 0;
        }

        foreach (var message in messages)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                await publisher.Publish(message.Envelope, ct).ConfigureAwait(false);
                message.MarkPublished(timeProvider.GetUtcNow());
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (ShouldRecordPublishFailure(exception, ct))
            {
                var attemptedAt = timeProvider.GetUtcNow();
                message.MarkPublishFailed(
                    attemptedAt,
                    attemptedAt.Add(GetRetryDelay(message.PublishAttempts)),
                    FormatPublishError(exception, relayOptions.StorePublishExceptionMessage));
                LogPublishFailed(
                    relayOptions.StorePublishExceptionMessage ? exception : null,
                    typeof(TContext).Name,
                    message.Id,
                    message.PublishAttempts,
                    exception.GetType().FullName ?? exception.GetType().Name);
            }

            await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return messages.Length;
    }

    private static TimeSpan GetRetryDelay(int failedAttempts) => Backoff.Delay(BaseRetryDelay, MaxRetryDelay, failedAttempts);

    private static bool ShouldRecordPublishFailure(Exception exception, CancellationToken ct)
    {
        return exception is not OutOfMemoryException
            && exception is not StackOverflowException
            && exception is not ThreadAbortException
            && (exception is not OperationCanceledException || !ct.IsCancellationRequested);
    }

    private static string FormatPublishError(Exception exception, bool storeExceptionMessage)
    {
        var message = storeExceptionMessage ? exception.Message : null;
        if (string.IsNullOrWhiteSpace(message))
        {
            message = exception.GetType().FullName ?? exception.GetType().Name;
        }

        return message.Length <= IntegrationEventOutboxMessage.LastPublishErrorMaxLength
            ? message
            : message[..IntegrationEventOutboxMessage.LastPublishErrorMaxLength];
    }

    [LoggerMessage(2104, LogLevel.Warning, "Outbox relay of {ContextName} failed to publish message {MessageId} on attempt {Attempt}; it will be retried. Error type: {ErrorType}.", EventName = "MessagePublishFailed")]
    private partial void LogPublishFailed(Exception? exception, string contextName, Guid messageId, int attempt, string errorType);
}
