using SharedKernel.Idempotency;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>
/// PostgreSQL tests of the reporting retention purge: what it reports, how its batches are bounded, and that the report
/// shares the purge transaction.
/// </summary>
/// <param name="fixture">Shared PostgreSQL fixture that supplies the isolated database.</param>
[Trait(TestTraitNames.ScopeName, "integration")]
[Trait(TestTraitNames.CategoryName, IntegrationTestTraitValues.DatabaseIntegrationCategory)]
[Trait(TestTraitNames.CapabilityName, TestTraits.IdempotencyCapability)]
public sealed class PostgreSqlIdempotencyRetentionReportTests(PostgreSqlFixture fixture) : IAsyncLifetime
{
    private const string TrackedScope = "documents.integration-event.signed.v1";
    private const string TrackedPrefix = "documents.";
    private const string UntrackedScope = "catalog.integration-event.tour.created.v1";

    private static readonly DateTimeOffset Old = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Cutoff = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Recent = new(2026, 9, 1, 12, 0, 0, TimeSpan.Zero);

    private PostgreSqlIdempotencyStoreScenario? scenario;

    private PostgreSqlIdempotencyStoreScenario Scenario =>
        scenario ?? throw new InvalidOperationException("Test scenario is not initialized.");

    /// <summary>
    /// Creates the PostgreSQL idempotency scenario for the test.
    /// </summary>
    public async ValueTask InitializeAsync()
    {
        scenario = await PostgreSqlIdempotencyStoreScenario.Create(fixture, TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// Disposes the scenario created for the test, if any.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        var currentScenario = scenario;
        scenario = null;

        if (currentScenario is not null)
        {
            await currentScenario.DisposeAsync();
        }
    }

    [Fact]
    public async Task Reporting_purge_reports_exactly_the_rows_it_deleted_with_their_stored_values()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var completed = await Scenario.Seed(UntrackedScope, "document-8", Old, ct);
        await Scenario.Complete(completed, Old.AddDays(1), ct);
        var started = await Scenario.Seed(TrackedScope, "document-9", Old.AddDays(2), ct);
        var unowned = await Scenario.Seed(UntrackedScope, null, Old.AddDays(3), ct);
        var preHeld = await Scenario.Seed(TrackedScope, "document-7", Old, ct);
        var guardHeld = await Scenario.Seed(TrackedScope, "document-6", Old, ct);
        var unattributed = await Scenario.Seed(TrackedScope, null, Old, ct);
        var recent = await Scenario.Seed(UntrackedScope, "document-8", Recent, ct);
        var guard = new RecordingPurgeGuard("document-6");
        var report = new RecordingPurgeReport();

        // Act
        var result = await Scenario.PurgeReporting(
            async (retention, _) => await retention.PurgeExpiredReporting(Cutoff, TrackedPrefix, ["document-7"], 100, report.Record, ct, guard: guard.Check),
            PurgeTransaction.OwnedByStore,
            ct);

        // Assert
        result.ShouldBe(new IdempotencyRetentionPurgeResult(Purged: 3, Held: 2, Unattributed: 1));
        report.Batches.ShouldHaveSingleItem("one batch reports once").ShouldBe(
        [
            RecordingPurgeReport.Expected(completed, Old, Old.AddDays(1), "document-8"),
            RecordingPurgeReport.Expected(started, Old.AddDays(2), null, "document-9"),
            RecordingPurgeReport.Expected(unowned, Old.AddDays(3), null, null),
        ]);
        await Scenario.ShouldHaveDeleted(completed, ct);
        await Scenario.ShouldHaveDeleted(started, ct);
        await Scenario.ShouldHaveDeleted(unowned, ct);
        await Scenario.ShouldHaveRetained(preHeld, ct);
        await Scenario.ShouldHaveRetained(guardHeld, ct);
        await Scenario.ShouldHaveRetained(unattributed, ct);
        await Scenario.ShouldHaveRetained(recent, ct);
    }

    [Fact]
    public async Task Inclusive_reporting_purge_reports_the_entry_touched_at_the_cutoff_that_the_strict_one_keeps()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var expired = await Scenario.Seed(UntrackedScope, "document-8", Old, ct);
        var atCutoff = await Scenario.Seed(UntrackedScope, "document-9", Cutoff, ct);
        var strict = new RecordingPurgeReport();
        var inclusive = new RecordingPurgeReport();

        // Act
        var strictResult = await Scenario.PurgeReporting(
            async (retention, _) => await retention.PurgeExpiredReporting(Cutoff, null, [], 100, strict.Record, ct),
            PurgeTransaction.OwnedByStore,
            ct);
        var inclusiveResult = await Scenario.PurgeReporting(
            async (retention, _) => await retention.PurgeExpiredThroughReporting(Cutoff, null, [], 100, inclusive.Record, ct),
            PurgeTransaction.OwnedByStore,
            ct);

        // Assert
        strictResult.Purged.ShouldBe(1L);
        strict.Entries.ShouldBe([RecordingPurgeReport.Expected(expired, Old, null, "document-8")]);
        inclusiveResult.Purged.ShouldBe(1L);
        inclusive.Entries.ShouldBe([RecordingPurgeReport.Expected(atCutoff, Cutoff, null, "document-9")]);
        await Scenario.ShouldHaveEntryCount(0, ct);
    }

    [Fact]
    public async Task Reporting_purge_reports_at_most_one_batch_per_call_until_every_expired_entry_is_reported()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var seeded = new List<IdempotencyOperation>();
        for (var day = 1; day <= 5; day++)
        {
            seeded.Add(await Scenario.Seed(UntrackedScope, "document-8", Old.AddDays(day), ct));
        }

        var report = new RecordingPurgeReport();
        var purged = new List<long>();

        // Act
        for (var call = 0; call < 4; call++)
        {
            var result = await Scenario.PurgeReporting(
                async (retention, _) => await retention.PurgeExpiredReporting(Cutoff, null, [], 2, report.Record, ct),
                PurgeTransaction.OwnedByStore,
                ct);
            purged.Add(result.Purged);
        }

        // Assert
        purged.ShouldBe([2L, 2L, 1L, 0L]);
        report.Batches.Select(static batch => batch.Length).ShouldBe([2, 2, 1], "a batch that deletes nothing is not reported");
        report.Entries.Select(static entry => entry.Key).ShouldBe(seeded.Select(static operation => operation.Key.Value), "batches report the oldest entries first");
        await Scenario.ShouldHaveEntryCount(0, ct);
    }

    [Fact]
    public async Task Concurrent_reporting_purges_report_disjoint_entries_that_together_are_the_deleted_rows()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var seeded = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < 20; index++)
        {
            var operation = await Scenario.Seed(UntrackedScope, "document-8", Old, ct);
            seeded.Add(operation.Key.Value);
        }

        var first = new RecordingPurgeReport();
        var second = new RecordingPurgeReport();

        // Act
        var results = await Task.WhenAll(
            Scenario.PurgeReporting(async (retention, _) => await retention.PurgeExpiredReporting(Cutoff, null, [], 20, first.Record, ct), PurgeTransaction.OwnedByStore, ct).AsTask(),
            Scenario.PurgeReporting(async (retention, _) => await retention.PurgeExpiredReporting(Cutoff, null, [], 20, second.Record, ct), PurgeTransaction.OwnedByStore, ct).AsTask());

        // Assert
        var reported = first.Entries.Concat(second.Entries).Select(static entry => entry.Key).ToArray();
        reported.ShouldBeEquivalentTo(seeded.ToArray(), "together the reports name every deleted row exactly once");
        first.Entries.Count().ShouldBe((int)results[0].Purged, "each report names exactly the rows its batch deleted");
        second.Entries.Count().ShouldBe((int)results[1].Purged, "each report names exactly the rows its batch deleted");
        await Scenario.ShouldHaveEntryCount(0, ct);
    }

    [Fact]
    public async Task Reporting_purge_in_a_rolled_back_transaction_leaves_neither_the_deletion_nor_the_recorded_history()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var firstExpired = await Scenario.Seed(UntrackedScope, "document-8", Old, ct);
        var secondExpired = await Scenario.Seed(TrackedScope, "document-9", Old.AddDays(1), ct);
        var report = new RecordingPurgeReport();

        // Act
        var result = await Scenario.PurgeReporting(
            async (retention, store) => await retention.PurgeExpiredReporting(Cutoff, null, [], 100, report.RecordingHistoryIn(store), ct),
            PurgeTransaction.CallerRollsBack,
            ct);

        // Assert
        result.Purged.ShouldBe(2L, "inside the transaction the batch deleted both entries");
        var reported = report.Entries.ToArray();
        reported.Length.ShouldBe(2, "the report ran inside the transaction before the rollback");
        await Scenario.ShouldHaveRetained(firstExpired, ct);
        await Scenario.ShouldHaveRetained(secondExpired, ct);
        await Scenario.ShouldHaveDeleted(RecordingPurgeReport.HistoryOf(reported[0]), ct);
        await Scenario.ShouldHaveDeleted(RecordingPurgeReport.HistoryOf(reported[1]), ct);
        await Scenario.ShouldHaveEntryCount(2, ct);
    }

    [Fact]
    public async Task Reporting_purge_in_a_committed_transaction_commits_the_recorded_history_with_the_deletion()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var expired = await Scenario.Seed(UntrackedScope, "document-8", Old, ct);
        var report = new RecordingPurgeReport();

        // Act
        var result = await Scenario.PurgeReporting(
            async (retention, store) => await retention.PurgeExpiredThroughReporting(Cutoff, null, [], 100, report.RecordingHistoryIn(store), ct),
            PurgeTransaction.CallerCommits,
            ct);

        // Assert
        result.Purged.ShouldBe(1L);
        var reported = report.Entries.ShouldHaveSingleItem();
        await Scenario.ShouldHaveDeleted(expired, ct);
        await Scenario.ShouldHaveRetained(RecordingPurgeReport.HistoryOf(reported), ct);
    }

    [Fact]
    public async Task Reporting_purge_without_a_transaction_records_the_history_in_the_transaction_of_the_store()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var expired = await Scenario.Seed(UntrackedScope, "document-8", Old, ct);
        var report = new RecordingPurgeReport();

        // Act
        var result = await Scenario.PurgeReporting(
            async (retention, store) => await retention.PurgeExpiredReporting(Cutoff, null, [], 100, report.RecordingHistoryIn(store), ct),
            PurgeTransaction.OwnedByStore,
            ct);

        // Assert
        result.Purged.ShouldBe(1L);
        var reported = report.Entries.ShouldHaveSingleItem();
        await Scenario.ShouldHaveDeleted(expired, ct);
        await Scenario.ShouldHaveRetained(RecordingPurgeReport.HistoryOf(reported), ct);
    }

    [Fact]
    public async Task Reporting_purge_whose_report_throws_deletes_nothing_records_nothing_and_propagates_the_exception()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var expired = await Scenario.Seed(UntrackedScope, "document-8", Old, ct);
        var report = new RecordingPurgeReport();
        var failure = new InvalidOperationException("history write failed");

        // Act
        var thrown = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await Scenario.PurgeReporting(
            async (retention, store) => await retention.PurgeExpiredReporting(Cutoff, null, [], 100, async (entries, ct) =>
            {
                await report.RecordingHistoryIn(store)(entries, ct);
                throw failure;
            }, ct),
            PurgeTransaction.OwnedByStore,
            ct));

        // Assert
        thrown.ShouldBeSameAs(failure);
        var reported = report.Entries.ShouldHaveSingleItem();
        await Scenario.ShouldHaveRetained(expired, ct);
        await Scenario.ShouldHaveDeleted(RecordingPurgeReport.HistoryOf(reported), ct);
        await Scenario.ShouldHaveEntryCount(1, ct);
    }
}
