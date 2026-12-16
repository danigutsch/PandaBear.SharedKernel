namespace SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

/// <summary>
/// Configures the inbox idempotency of the integration event handlers of one consumer.
/// </summary>
/// <param name="InboxScopePrefix">
/// The prefix of the inbox operation scopes, such as <c>catalog.integration-event.</c>. It is the prefix that
/// <see cref="IntegrationEventRegistration{TContext}.WithPostgreSqlInboxDuplicates"/> registers for the consumer, so a skipped duplicate is recorded for it.
/// </param>
/// <param name="Telemetry">The telemetry names and instruments of the bounded context.</param>
public sealed record IdempotentIntegrationEventOptions(string InboxScopePrefix, IntegrationEventHandlingTelemetry Telemetry);
