using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.Idempotency;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>An open REPEATABLE READ or SERIALIZABLE transaction of one caller that has already taken its snapshot.</summary>
internal sealed class PostgreSqlInboxDuplicateSnapshot(AsyncServiceScope scope, IDbContextTransaction transaction) : IAsyncDisposable
{
    /// <summary>Records an observation in the transaction and commits it.</summary>
    public async Task<bool> Record(IdempotencyScope inboxScope, Guid eventId, DateTimeOffset observedAt, CancellationToken ct)
    {
        var recorder = scope.ServiceProvider.GetRequiredService<IntegrationEventInboxDuplicateRecorder<ConsumerTransportDbContext>>();
        var recorded = await recorder.Record(inboxScope, eventId, observedAt, ct);
        await transaction.CommitAsync(ct);
        return recorded;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await transaction.DisposeAsync();
        await scope.DisposeAsync();
    }
}
