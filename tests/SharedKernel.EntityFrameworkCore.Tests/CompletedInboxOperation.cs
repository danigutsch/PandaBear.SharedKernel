using SharedKernel.Idempotency;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>An inbox operation of a new event that was started and completed.</summary>
/// <param name="EventId">The identifier of the event.</param>
/// <param name="Operation">The completed operation.</param>
internal sealed record CompletedInboxOperation(Guid EventId, IdempotencyOperation Operation);
