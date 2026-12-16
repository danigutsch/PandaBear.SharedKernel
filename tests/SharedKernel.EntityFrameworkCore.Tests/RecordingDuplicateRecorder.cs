using SharedKernel.Idempotency;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>An <see cref="IIntegrationEventDuplicateRecorder"/> that remembers its calls and can fail.</summary>
internal sealed class RecordingDuplicateRecorder : IIntegrationEventDuplicateRecorder
{
    /// <summary>Gets the recorded duplicates.</summary>
    public List<(IdempotencyScope Scope, Guid EventId, DateTimeOffset ObservedAt)> Recorded { get; } = [];

    /// <summary>Gets or sets an exception that <see cref="Record"/> throws, or <see langword="null"/>.</summary>
    public Exception? FailWith { get; set; }

    /// <inheritdoc />
    public Task<bool> Record(IdempotencyScope inboxScope, Guid eventId, DateTimeOffset observedAt, CancellationToken ct)
    {
        if (FailWith is { } failure)
        {
            throw failure;
        }

        Recorded.Add((inboxScope, eventId, observedAt));

        return Task.FromResult(true);
    }
}
