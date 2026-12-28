using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SharedKernel.Scheduling;

namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Claims and consumes pending transport messages for one named consumer.
/// </summary>
/// <param name="scopeFactory">Factory for the per-batch service scope.</param>
/// <param name="timeProvider">Clock for claim and retry times.</param>
/// <param name="options">Monitor that supplies the per-context consumer options.</param>
/// <param name="logger">Logger that receives each failed attempt with its exception and each deferred attempt with its exception type only; stored failure state keeps only the exception type.</param>
/// <param name="consumerName">Name of the consumer whose messages are handled.</param>
internal sealed partial class PostgreSqlIntegrationEventTransportConsumer<TContext>(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptionsMonitor<IntegrationEventOutboxRelayOptions> options,
    ILogger<PostgreSqlIntegrationEventTransportConsumer<TContext>> logger,
    string consumerName)
    where TContext : DbContext
{
    private const int MaxRetryDelaySeconds = 300;
    private static readonly TimeSpan BaseRetryDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan MaxFailureRetryDelay = TimeSpan.FromSeconds(256);

    /// <summary>Consumes one batch sized by the context's configured consumer options and returns how many messages were handled.</summary>
    public async ValueTask<int> ConsumePending(CancellationToken ct) =>
        await ConsumePending(options.Get(IntegrationEventOptionsNames.Consumer<TContext>()).BatchSize, ct).ConfigureAwait(false);

    /// <summary>Claims up to <paramref name="batchSize" /> due messages, hands them to their handlers, and returns how many were handled.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="batchSize"/> is zero or negative.</exception>
    public async ValueTask<int> ConsumePending(int batchSize, CancellationToken ct)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var scope = scopeFactory.CreateAsyncScope();
        await using var scopeDisposal = scope.ConfigureAwait(false);
        var dbContext = scope.ServiceProvider.GetRequiredService<TContext>();
        var publisher = scope.ServiceProvider.GetRequiredService<IEventEnvelopePublisher>();
        var now = timeProvider.GetUtcNow();
        var claimedBy = Guid.CreateVersion7().ToString("N");
        var consumerOptions = options.Get(IntegrationEventOptionsNames.Consumer<TContext>());
        var claimedUntil = now.Add(consumerOptions.ClaimLeaseDuration);
        var messages = await PostgreSqlIntegrationEventTransportClaimSql.ClaimPending(
            dbContext,
            consumerName,
            batchSize,
            now,
            claimedBy,
            claimedUntil,
            ct).ConfigureAwait(false);

        foreach (var message in messages)
        {
            ct.ThrowIfCancellationRequested();

            try
            {
                await publisher.Publish(message.Envelope, ct).ConfigureAwait(false);
                message.MarkProcessed(timeProvider.GetUtcNow());
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (ShouldRecordConsumeFailure(exception, ct))
            {
                var attemptedAt = timeProvider.GetUtcNow();
                if (consumerOptions.DeferConsumeWhen?.Invoke(exception) == true)
                {
                    var nextAttemptAt = attemptedAt.Add(GetDeferralDelay(message));
                    message.MarkConsumeDeferred(attemptedAt, nextAttemptAt);
                    LogConsumeDeferred(consumerName, message.Id, message.ConsumeAttempts, DescribeConsumeFailure(exception), nextAttemptAt);
                }
                else if (message.ConsumeAttempts + 1 >= consumerOptions.MaxConsumeAttempts)
                {
                    message.MarkPoisoned(attemptedAt, DescribeConsumeFailure(exception));
                    LogMessagePoisoned(exception, consumerName, message.Id, message.ConsumeAttempts);
                }
                else
                {
                    message.MarkConsumeFailed(
                        attemptedAt,
                        attemptedAt.Add(GetRetryDelay(message.ConsumeAttempts)),
                        DescribeConsumeFailure(exception));
                    LogConsumeFailed(exception, consumerName, message.Id, message.ConsumeAttempts);
                }
            }

            await dbContext.SaveChangesAsync(ct).ConfigureAwait(false);
        }

        return messages.Length;
    }

    private static TimeSpan GetRetryDelay(int failedAttempts) => Backoff.Delay(BaseRetryDelay, MaxFailureRetryDelay, failedAttempts);

    /// <summary>
    /// Doubles the delay the message waited before this attempt, kept between one second and the retry cap, so repeated
    /// deferrals back off without a stored deferral counter. A message that never waited starts at one second.
    /// </summary>
    private static TimeSpan GetDeferralDelay(IntegrationEventTransportMessage message)
    {
        var previousDelay = (message.NextConsumeAttemptAt - message.LastConsumeAttemptAt) ?? TimeSpan.Zero;

        return TimeSpan.FromTicks(Math.Clamp(
            previousDelay.Ticks * 2,
            TimeSpan.TicksPerSecond,
            MaxRetryDelaySeconds * TimeSpan.TicksPerSecond));
    }

    private static bool ShouldRecordConsumeFailure(Exception exception, CancellationToken ct)
    {
        return exception is not OutOfMemoryException
            && exception is not StackOverflowException
            && exception is not ThreadAbortException
            && (exception is not OperationCanceledException || !ct.IsCancellationRequested);
    }

    private static string DescribeConsumeFailure(Exception exception)
    {
        return exception.GetType().FullName ?? exception.GetType().Name;
    }

    [LoggerMessage(2101, LogLevel.Warning, "Transport consumer {ConsumerName} failed to handle message {MessageId} on attempt {Attempt}; it will be retried", EventName = "MessageHandlingFailed")]
    private partial void LogConsumeFailed(Exception exception, string consumerName, Guid messageId, int attempt);

    [LoggerMessage(2103, LogLevel.Information, "Transport consumer {ConsumerName} deferred message {MessageId} on {ErrorType} without using an attempt ({Attempt} used); it will be retried at {NextAttemptAt}", EventName = "MessageHandlingDeferred")]
    private partial void LogConsumeDeferred(string consumerName, Guid messageId, int attempt, string errorType, DateTimeOffset nextAttemptAt);

    [LoggerMessage(2102, LogLevel.Error, "Transport consumer {ConsumerName} poisoned message {MessageId} after attempt {Attempt}", EventName = "MessagePoisoned")]
    private partial void LogMessagePoisoned(Exception exception, string consumerName, Guid messageId, int attempt);
}
