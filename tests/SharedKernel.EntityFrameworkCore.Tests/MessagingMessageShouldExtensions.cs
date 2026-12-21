using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Named expectations on the stored outbox and transport messages.</summary>
internal static class MessagingMessageShouldExtensions
{
    /// <summary>Asserts that no relay holds a claim on the outbox message.</summary>
    public static void ShouldBeUnclaimed(this IntegrationEventOutboxMessage message)
    {
        message.ClaimedBy.ShouldBeNull();
        message.ClaimedUntil.ShouldBeNull();
    }

    /// <summary>Asserts that no consumer holds a claim on the transport message.</summary>
    public static void ShouldBeUnclaimed(this IntegrationEventTransportMessage message)
    {
        message.ClaimedBy.ShouldBeNull();
        message.ClaimedUntil.ShouldBeNull();
    }

    /// <summary>Asserts that the outbox message was published at the given time and released its claim.</summary>
    public static void ShouldBePublishedAt(this IntegrationEventOutboxMessage message, DateTimeOffset publishedAt)
    {
        message.PublishedAt.ShouldBe(publishedAt);
        message.ShouldBeUnclaimed();
    }

    /// <summary>Asserts that the outbox message recorded one failed publication with the given error.</summary>
    public static void ShouldHaveOneFailedPublication(this IntegrationEventOutboxMessage message, string? expectedError)
    {
        message.PublishAttempts.ShouldBe(1);
        message.LastPublishError.ShouldBe(expectedError);
    }

    /// <summary>Asserts that no consume failure is counted against the transport message.</summary>
    public static void ShouldHaveNoCountedFailure(this IntegrationEventTransportMessage message)
    {
        message.ConsumeAttempts.ShouldBe(0);
        message.PoisonedAt.ShouldBeNull();
        message.LastConsumeError.ShouldBeNull();
    }
}
