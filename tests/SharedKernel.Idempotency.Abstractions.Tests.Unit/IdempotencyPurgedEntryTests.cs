namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>Verifies the value semantics of a purged idempotency entry report.</summary>
public sealed class IdempotencyPurgedEntryTests
{
    [Fact]
    public void Purged_entry_compares_by_its_stored_values()
    {
        // Arrange
        var startedAt = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
        var first = new IdempotencyPurgedEntry("documents.signed.v1", "key-1", startedAt, startedAt.AddMinutes(1), "document-7");

        // Act
        var same = first with { };
        var otherKey = first with { Key = "key-2" };

        // Assert
        same.ShouldBe(first);
        otherKey.ShouldNotBe(first, "the key identifies the entry inside its scope");
    }
}
