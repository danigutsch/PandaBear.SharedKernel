using System.Collections.Concurrent;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>A consent record store that keeps the records in memory, in the order they were written.</summary>
internal sealed class InMemoryConsentRecordStore : IConsentRecordStore
{
    private readonly ConcurrentQueue<ConsentRecord> _records = new();

    /// <summary>Gets the records written so far.</summary>
    public IReadOnlyList<ConsentRecord> Records => [.. _records];

    /// <inheritdoc />
    public ValueTask Record(ConsentRecord record, CancellationToken cancellationToken)
    {
        _records.Enqueue(record);
        return ValueTask.CompletedTask;
    }
}
