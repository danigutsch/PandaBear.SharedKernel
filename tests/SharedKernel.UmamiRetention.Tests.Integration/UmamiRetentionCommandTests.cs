namespace SharedKernel.UmamiRetention.Tests.Integration;

/// <summary>Runs the <c>umami-retention</c> command as a scheduler does.</summary>
/// <param name="fixture">The PostgreSQL server of the assembly.</param>
public sealed class UmamiRetentionCommandTests(PostgreSqlTestServerFixture fixture) : PostgreSqlDatabaseTestBase(fixture)
{
    [Fact]
    public async Task A_run_reads_the_connection_from_the_environment_and_prints_one_summary_line()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(5, UmamiDatabase.Expired, ct);

        // Act
        var run = await RetentionCommand.Run(ConnectionString, umami.Clock, "run", "--row-months", "13");

        // Assert
        run.ExitCode.ShouldBe(0, run.Error);
        run.Output.ShouldBe("cutoff=2025-11-24 rows_aggregated=5 rows_deleted=10 combinations_suppressed=0 undated_rows_deleted=0\n");
    }

    [Fact]
    public async Task A_run_reads_the_connection_from_a_file()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Visitors(5, UmamiDatabase.Expired, ct);
        using var directory = new TemporaryDirectory();
        var file = Path.Join(directory.Path, "connection");
        await File.WriteAllTextAsync(file, ConnectionString + "\n", ct);

        // Act
        var run = await RetentionCommand.Run(null, umami.Clock, "run", "--row-months", "13", "--connection-file", file);

        // Assert
        run.ExitCode.ShouldBe(0, run.Error);
        run.Output.ShouldContain("rows_aggregated=5 ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_failed_run_exits_2_and_shows_no_row()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var umami = await UmamiDatabase.Migrated(DataSource, ct);
        await umami.Job().Run(ct);
        await umami.Visitors(5, UmamiDatabase.Expired, ct, "/canary");
        await umami.FailTotalsOf("2025-11-23", ct);

        // Act
        var run = await RetentionCommand.Run(ConnectionString, umami.Clock, "run", "--row-months", "13");

        // Assert
        run.ShouldFail(2, "The database refused a statement: P0001 injected failure");
        run.Error.ShouldNotContain("canary", StringComparison.Ordinal);
        run.Output.ShouldBeEmpty();
    }
}
