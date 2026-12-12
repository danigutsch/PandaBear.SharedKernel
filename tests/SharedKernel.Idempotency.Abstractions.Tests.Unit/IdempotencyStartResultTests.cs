using System.Globalization;

namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>
/// Tests the IdempotencyStartResult factory methods.
/// </summary>
public sealed class IdempotencyStartResultTests
{
    [Fact]
    public void StartedNew_creates_ownership_result()
    {
        // Act
        var result = IdempotencyStartResult.StartedNew();

        // Assert
        result.Started.ShouldBeTrue();
        result.ExistingEntry.ShouldBeNull();
    }

    [Fact]
    public void AlreadyStarted_carries_existing_entry()
    {
        // Arrange
        var operation = new IdempotencyOperation(
            IdempotencyScope.From("request:create-booking"),
            IdempotencyKey.From("request-123"));
        var entry = new IdempotencyEntry(
            operation,
            IdempotencyEntryState.Completed,
            DateTimeOffset.Parse("2026-06-21T10:00:00Z", CultureInfo.InvariantCulture),
            DateTimeOffset.Parse("2026-06-21T10:00:01Z", CultureInfo.InvariantCulture),
            "sha256:result");

        // Act
        var result = IdempotencyStartResult.AlreadyStarted(entry);

        // Assert
        result.Started.ShouldBeFalse();
        result.ExistingEntry.ShouldBeSameAs(entry);
    }

    [Fact]
    public void AlreadyStarted_rejects_null_entry()
    {
        // Arrange
        IdempotencyEntry entry = null!;

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Action)(() =>
        {
            _ = IdempotencyStartResult.AlreadyStarted(entry);
        }));
    }
}
