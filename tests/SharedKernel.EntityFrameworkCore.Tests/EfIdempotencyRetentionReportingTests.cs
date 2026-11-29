using SharedKernel.Idempotency;
using SharedKernel.Idempotency.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// Tests that the reporting purges of the EF Core retention store validate their input before touching the database.
/// </summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CoreBehaviorCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.IdempotencyCapability)]
public sealed class EfIdempotencyRetentionReportingTests
{
    private static readonly DateTimeOffset Cutoff = new(2026, 10, 31, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task PurgeExpiredReporting_rejects_a_missing_report()
    {
        // Arrange
        await using var dbContext = ConsumerIdempotencyTestServices.Create();
        IIdempotencyRetentionStore retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);
        Func<Task> purge = async () => await retention.PurgeExpiredReporting(Cutoff, null, [], 10, null!, CancellationToken.None);

        // Act
        var exception = await purge.ShouldThrow<ArgumentNullException>();

        // Assert
        exception.ParamName.ShouldBe("report");
    }

    [Fact]
    public async Task PurgeExpiredThroughReporting_rejects_a_missing_report()
    {
        // Arrange
        await using var dbContext = ConsumerIdempotencyTestServices.Create();
        IIdempotencyRetentionStore retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);
        Func<Task> purge = async () => await retention.PurgeExpiredThroughReporting(Cutoff, null, [], 10, null!, CancellationToken.None);

        // Act
        var exception = await purge.ShouldThrow<ArgumentNullException>();

        // Assert
        exception.ParamName.ShouldBe("report");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task PurgeExpiredReporting_rejects_a_batch_size_that_is_not_positive(int batchSize)
    {
        // Arrange
        await using var dbContext = ConsumerIdempotencyTestServices.Create();
        IIdempotencyRetentionStore retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);
        var report = new RecordingPurgeReport();
        Func<Task> purge = async () => await retention.PurgeExpiredReporting(Cutoff, null, [], batchSize, report.Record, CancellationToken.None);

        // Act
        var exception = await purge.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        exception.ParamName.ShouldBe(nameof(batchSize));
        report.Batches.ShouldBeEmpty("an invalid purge must not report anything");
    }

    [Fact]
    public async Task PurgeExpiredThroughReporting_requires_the_postgresql_provider()
    {
        // Arrange
        await using var dbContext = ConsumerIdempotencyTestServices.Create();
        IIdempotencyRetentionStore retention = new EfIdempotencyRetentionStore<ConsumerIdempotencyDbContext>(dbContext);
        var report = new RecordingPurgeReport();
        Func<Task> purge = async () => await retention.PurgeExpiredThroughReporting(Cutoff, null, [], 10, report.Record, CancellationToken.None);

        // Act
        var exception = await purge.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("Npgsql.EntityFrameworkCore.PostgreSQL", StringComparison.Ordinal);
        report.Batches.ShouldBeEmpty("a purge on another provider must not report anything");
    }
}
