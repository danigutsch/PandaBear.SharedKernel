namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Tests that the reporting purges of the EF Core retention store validate their input before touching the database.
/// </summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.IdempotencyCapability)]
public sealed class EfIdempotencyRetentionReportingTests
{
    private static readonly DateTimeOffset Cutoff = new(2026, 10, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task PurgeExpiredReporting_rejects_a_missing_report()
    {
        // Arrange
        await using var scenario = InMemoryIdempotencyScenario.Empty();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>(async () => await scenario.Retention.PurgeExpiredReporting(Cutoff, null, [], 10, null!, CancellationToken.None));

        // Assert
        exception.ParamName.ShouldBe("report");
    }

    [Fact]
    public async Task PurgeExpiredThroughReporting_rejects_a_missing_report()
    {
        // Arrange
        await using var scenario = InMemoryIdempotencyScenario.Empty();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>(async () => await scenario.Retention.PurgeExpiredThroughReporting(Cutoff, null, [], 10, null!, CancellationToken.None));

        // Assert
        exception.ParamName.ShouldBe("report");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task PurgeExpiredReporting_rejects_a_batch_size_that_is_not_positive(int batchSize)
    {
        // Arrange
        await using var scenario = InMemoryIdempotencyScenario.Empty();
        var report = new RecordingPurgeReport();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<ArgumentOutOfRangeException>(async () => await scenario.Retention.PurgeExpiredReporting(Cutoff, null, [], batchSize, report.Record, CancellationToken.None));

        // Assert
        exception.ParamName.ShouldBe(nameof(batchSize));
        report.Batches.ShouldBeEmpty("an invalid purge must not report anything");
    }

    [Fact]
    public async Task PurgeExpiredThroughReporting_requires_the_postgresql_provider()
    {
        // Arrange
        await using var scenario = InMemoryIdempotencyScenario.Empty();
        var report = new RecordingPurgeReport();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await scenario.Retention.PurgeExpiredThroughReporting(Cutoff, null, [], 10, report.Record, CancellationToken.None));

        // Assert
        exception.Message.ShouldContain("Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal);
        report.Batches.ShouldBeEmpty("a purge on another provider must not report anything");
    }
}
