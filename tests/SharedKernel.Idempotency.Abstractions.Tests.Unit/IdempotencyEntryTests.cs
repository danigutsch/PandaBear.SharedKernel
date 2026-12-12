namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>
/// Tests the retention owner carried by an <see cref="IdempotencyEntry"/>.
/// </summary>
public sealed class IdempotencyEntryTests
{
    private static readonly IdempotencyOperation Operation = new(
        IdempotencyScope.From("projection:catalog-tour"),
        IdempotencyKey.From("event-42"));

    private static readonly DateTimeOffset StartedAt = new(2026, 10, 31, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Entry_reports_no_retention_owner_unless_one_is_set()
    {
        // Act
        var entry = new IdempotencyEntry(Operation, IdempotencyEntryState.Started, StartedAt, null, null);

        var owned = new IdempotencyEntry(Operation, IdempotencyEntryState.Started, StartedAt, null, null)
        {
            RetentionOwner = "document-7",
        };

        // Assert
        entry.RetentionOwner.ShouldBeNull();
        owned.RetentionOwner.ShouldBe("document-7");
    }
}
