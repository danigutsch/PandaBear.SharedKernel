namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Configures the EF Core integration event outbox relay.
/// </summary>
public sealed class IntegrationEventOutboxRelayOptions
{
    /// <summary>
    /// Gets or sets the maximum number of outbox messages claimed per relay batch.
    /// </summary>
    public int BatchSize { get; set; } = 20;

    /// <summary>
    /// Gets or sets how long the hosted relay waits after draining available messages.
    /// </summary>
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Gets or sets how long a relay claim remains active before another relay may retry the message.
    /// </summary>
    public TimeSpan ClaimLeaseDuration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// Gets or sets whether the outbox relay persists only the publisher exception type. The default stores bounded exception text.
    /// </summary>
    public bool StorePublishExceptionTypeOnly { get; set; }

    /// <summary>
    /// Gets or sets how many times a transport consumer attempts a message before it is poisoned; <see langword="null" />
    /// retries without limit. Outbox relays ignore this setting.
    /// </summary>
    public int? MaxConsumeAttempts { get; set; }

    /// <summary>
    /// Gets or sets a rule that marks a handler exception as a deferral rather than a failure; <see langword="null" />
    /// treats every exception as a failure. Outbox relays ignore this setting.
    /// </summary>
    /// <remarks>
    /// Return <see langword="true" /> only for an exception that reports a known, temporary consumer state that the
    /// consumer leaves on its own, such as a projection that is being recovered. A deferred message is retried later
    /// without using an attempt, so it is never poisoned while it is deferred. Each deferral waits twice as long as the
    /// previous retry, starting at one second and capped at five minutes. Ordinary failures must keep returning
    /// <see langword="false" /> so that they count toward <see cref="MaxConsumeAttempts" />.
    /// </remarks>
    public Func<Exception, bool>? DeferConsumeWhen { get; set; }
}
