namespace SharedKernel.UmamiRetention.Tests.Integration;

/// <summary>Runs the job against PostgreSQL with the tables that Umami's own migrations create.</summary>
/// <param name="fixture">The PostgreSQL server of the assembly.</param>
public sealed class UmamiRetentionJobTests(PostgreSqlTestServerFixture fixture) : PostgreSqlDatabaseTestBase(fixture)
{
    private static readonly DateOnly ExpiredDay = new(2025, 11, 23);

    [Fact]
    public async Task Expired_rows_end_as_one_total_and_leave_every_visit_table()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        for (var visitor = 0; visitor < 5; visitor++)
        {
            await umami.HitWithDetails(Guid.NewGuid(), UmamiDatabase.Expired, ct);
        }

        // Act
        var report = await umami.Job().Run(ct);

        // Assert
        var totals = await umami.Totals(ct);
        var total = totals.ShouldHaveSingleItem();
        total.ShouldBe(new DailyTotal(ExpiredDay, umami.Website, "/tours", "search.example", "NZ", "desktop", 5));
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(0, "every row is older than the period");
        report.ShouldBe(new UmamiRetentionReport(new DateOnly(2025, 11, 24), RowsAggregated: 5, RowsDeleted: 45, CombinationsSuppressed: 0, UndatedRowsDeleted: 0));
    }

    [Fact]
    public async Task Newer_rows_stay_even_when_their_session_also_has_expired_events()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        var session = Guid.NewGuid();
        await umami.HitWithDetails(session, UmamiDatabase.Expired, ct);
        await umami.HitWithDetails(session, UmamiDatabase.Kept, ct);

        // Act
        var report = await umami.Job().Run(ct);

        // Assert
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(1, "the session and its rows of the first kept day stay");
        report.RowsDeleted.ShouldBe(8, "one expired row leaves each table except the session's");
    }

    [Fact]
    public async Task A_combination_with_too_few_visitors_is_not_stored_however_often_they_reload()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(3, UmamiDatabase.Expired, ct);
        var reloading = Guid.NewGuid();
        for (var reload = 0; reload < 10; reload++)
        {
            await umami.Hit(reloading, UmamiDatabase.Expired, ct);
        }

        // Act
        var report = await umami.Job().Run(ct);

        // Assert
        var totals = await umami.Totals(ct);
        totals.ShouldBeEmpty("four visitors are fewer than five, also in the remainder");
        report.CombinationsSuppressed.ShouldBe(1);
        report.RowsAggregated.ShouldBe(0);
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(0, "suppressed rows are deleted too");
    }

    [Fact]
    public async Task Small_combinations_share_a_remainder_that_obeys_the_minimum()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(5, UmamiDatabase.Expired, ct, "/large");
        await umami.Visitors(4, UmamiDatabase.Expired, ct, "/small");
        await umami.Visitors(1, UmamiDatabase.Expired, ct, "/smaller");

        // Act
        var report = await umami.Job().Run(ct);

        // Assert
        var totals = await umami.Totals(ct);
        totals.ShouldBe(
        [
            new DailyTotal(ExpiredDay, umami.Website, "/large", "search.example", "NZ", "desktop", 5),
            new DailyTotal(ExpiredDay, umami.Website, null, null, null, null, 5),
        ]);
        report.CombinationsSuppressed.ShouldBe(2);
        report.RowsAggregated.ShouldBe(10);
    }

    [Fact]
    public async Task A_rerun_changes_nothing()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(5, UmamiDatabase.Expired, ct);
        await umami.Visitors(2, UmamiDatabase.Kept, ct);
        await umami.Job().Run(ct);
        var totalsBefore = await umami.Totals(ct);
        var rowsBefore = await umami.RowsPerTable(ct);

        // Act
        var report = await umami.Job().Run(ct);

        // Assert
        report.ShouldBe(new UmamiRetentionReport(new DateOnly(2025, 11, 24), 0, 0, 0, 0));
        var totalsAfter = await umami.Totals(ct);
        totalsAfter.ShouldBe(totalsBefore);
        var rowsAfter = await umami.RowsPerTable(ct);
        rowsAfter.ShouldBe(rowsBefore);
        rowsAfter["website_event"].ShouldBe(2);
    }

    [Fact]
    public async Task A_failure_halfway_deletes_nothing_that_has_no_total()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Job().Run(ct);
        await umami.Visitors(5, UmamiDatabase.Expired.AddDays(-1), ct);
        await umami.Visitors(6, UmamiDatabase.Expired, ct);
        await umami.FailTotalsOf("2025-11-23", ct);

        // Act
        Func<Task> run = async () => await umami.Job().Run(ct);

        // Assert
        await run.ShouldThrow<PostgresException>();
        var totals = await umami.Totals(ct);
        totals.ShouldBe([new DailyTotal(ExpiredDay.AddDays(-1), umami.Website, "/tours", "search.example", "NZ", "desktop", 5)]);
        var rows = await umami.RowsPerTable(ct);
        rows["website_event"].ShouldBe(6, "the failed batch deleted nothing");
        rows["session"].ShouldBe(11, "sessions go last");
    }

    [Fact]
    public async Task The_run_after_a_failure_finishes_without_losing_or_repeating_a_day()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Job().Run(ct);
        await umami.Visitors(5, UmamiDatabase.Expired.AddDays(-1), ct);
        await umami.Visitors(6, UmamiDatabase.Expired, ct);
        await umami.FailTotalsOf("2025-11-23", ct);
        Func<Task> failing = async () => await umami.Job().Run(ct);
        await failing.ShouldThrow<PostgresException>();
        await umami.RepairTotals(ct);

        // Act
        await umami.Job().Run(ct);

        // Assert
        var totals = await umami.Totals(ct);
        totals.ShouldBe(
        [
            new DailyTotal(ExpiredDay.AddDays(-1), umami.Website, "/tours", "search.example", "NZ", "desktop", 5),
            new DailyTotal(ExpiredDay, umami.Website, "/tours", "search.example", "NZ", "desktop", 6),
        ]);
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(0, "the next run finishes the work");
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public async Task Link_and_pixel_hits_expire_although_their_ID_is_no_website(int eventType)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        var source = Guid.NewGuid();
        await umami.Visitors(5, UmamiDatabase.Expired, ct, "/", source, eventType);

        // Act
        await umami.Job().Run(ct);

        // Assert
        var totals = await umami.Totals(ct);
        var total = totals.ShouldHaveSingleItem();
        total.WebsiteId.ShouldBe(source);
        total.Views.ShouldBe(5);
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(0, "rows expire by age for every id");
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public async Task Custom_events_and_performance_rows_expire_without_counting_as_views(int eventType)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(5, UmamiDatabase.Expired, ct, eventType: eventType);

        // Act
        await umami.Job().Run(ct);

        // Assert
        var totals = await umami.Totals(ct);
        totals.ShouldBeEmpty();
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(0, "they are rows about a visit too");
    }

    [Fact]
    public async Task Rows_without_a_date_are_deleted_and_reported()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(5, at: null, ct);

        // Act
        var report = await umami.Job(batchRows: 2).Run(ct);

        // Assert
        report.UndatedRowsDeleted.ShouldBe(10, "five events and five sessions");
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(0, "a row without a date would otherwise stay for ever");
    }

    [Fact]
    public async Task A_recently_saved_replay_goes_with_its_expired_recording()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.HitWithDetails(Guid.NewGuid(), UmamiDatabase.Expired, ct);
        await umami.Execute("update session_replay_saved set created_at = '2026-12-01'", ct);

        // Act
        await umami.Job().Run(ct);

        // Assert
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(0, "the saved entry would keep the visit id of a visit that is gone");
    }

    [Fact]
    public async Task Small_batches_never_split_a_combination_and_a_query_string_never_reaches_a_total()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(3, UmamiDatabase.Expired, ct, "/a?email=one");
        await umami.Visitors(3, UmamiDatabase.Expired, ct, "/a?email=two");
        await umami.Visitors(5, UmamiDatabase.Expired, ct, "/b");

        // Act
        await umami.Job(batchRows: 1).Run(ct);

        // Assert
        var totals = await umami.Totals(ct);
        totals.Select(static total => (total.Page, total.Views)).ToArray().ShouldBe([("/a", 6L), ("/b", 5L)]);
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(0, "the batches together cover the day");
    }

    [Theory]
    [InlineData("alter table website_event rename column referrer_domain to referrer", "website_event.referrer_domain")]
    [InlineData("create table visit_note (visit_id uuid, note text)", "visit_note")]
    public async Task An_unsupported_layout_is_refused_before_anything_changes(string change, string named)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(5, UmamiDatabase.Expired, ct);
        await umami.Execute(change, ct);

        // Act
        Func<Task> run = async () => await umami.Job().Run(ct);

        // Assert
        var refusal = await run.ShouldThrow<UmamiRetentionException>();
        refusal.Message.ShouldContain(named, StringComparison.Ordinal);
        var rows = await umami.RowsPerTable(ct);
        rows["website_event"].ShouldBe(5);
    }

    [Theory]
    [InlineData("0044-03-15 12:00:00+00 BC")]
    [InlineData("1970-01-01 00:00:00+00")]
    public async Task A_far_backdated_event_does_not_stop_the_run(string date)
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(1, UmamiDatabase.Kept, ct);
        await umami.Execute($"update website_event set created_at = '{date}'; update session set created_at = '{date}'", ct);

        // Act
        var report = await umami.Job().Run(ct);

        // Assert
        report.CombinationsSuppressed.ShouldBe(1);
        var rows = await umami.RowsPerTable(ct);
        rows.ShouldAllHave(0, "the public collection API accepts any timestamp");
    }

    [Fact]
    public async Task An_event_dated_infinity_stops_the_run_instead_of_repeating_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(1, UmamiDatabase.Kept, ct);
        await umami.Execute("update website_event set created_at = '-infinity'", ct);

        // Act
        Func<Task> run = async () => await umami.Job().Run(ct);

        // Assert
        await run.ShouldThrow<UmamiRetentionException>();
    }

    [Fact]
    public async Task A_second_run_at_the_same_time_is_refused()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Job().Run(ct);
        await umami.Visitors(5, UmamiDatabase.Expired, ct);
        await using var connection = await DataSource.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(ct);
        await using var block = new NpgsqlCommand("lock table umami_retention.daily_total in access exclusive mode", connection, transaction);
        await block.ExecuteNonQueryAsync(ct);
        var first = umami.Job().Run(ct);
        await PostgreSqlBlockedSessions.WaitForCount(DataSource, 1, ct);

        // Act
        Func<Task> second = async () => await umami.Job().Run(ct);

        // Assert
        await second.ShouldThrow<UmamiRetentionException>();
        await transaction.RollbackAsync(ct);
        var report = await first;
        report.RowsAggregated.ShouldBe(5);
    }

    [Fact]
    public async Task The_documented_database_rights_are_enough()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(5, UmamiDatabase.Expired, ct);
        await using var role = await RetentionRole.Create(DataSource, ConnectionString, ct);
        var job = new UmamiRetentionJob(role.DataSource, new UmamiRetentionOptions { RowMonths = UmamiDatabase.RowMonths }, umami.Clock);

        // Act
        var report = await job.Run(ct);

        // Assert
        report.RowsAggregated.ShouldBe(5);
        report.RowsDeleted.ShouldBe(10);
    }

    [Theory]
    [InlineData(0, 5, 1)]
    [InlineData(1, 1, 1)]
    [InlineData(1, 5, 0)]
    public void Options_that_would_keep_nothing_or_show_a_single_visitor_are_refused(int rowMonths, int minimumVisitors, int batchRows)
    {
        // Arrange
        var options = new UmamiRetentionOptions { RowMonths = rowMonths, MinimumVisitors = minimumVisitors, BatchRows = batchRows };

        // Act
        Action create = () => _ = new UmamiRetentionJob(DataSource, options, TimeProvider.System);

        // Assert
        create.ShouldThrow<ArgumentOutOfRangeException>();
    }
}
