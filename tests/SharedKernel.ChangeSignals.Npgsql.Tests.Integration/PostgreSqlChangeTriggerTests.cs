namespace SharedKernel.ChangeSignals.Npgsql.Tests.Integration;

/// <summary>Tests which notices the generated triggers send, as a listener on a real server receives them.</summary>
/// <param name="fixture">The shared PostgreSQL test server fixture that supplies the per-test database.</param>
public sealed class PostgreSqlChangeTriggerTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    [Fact]
    public async Task A_notice_arrives_after_the_commit_and_none_after_a_rollback()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);
        await using var connection = await DataSource.OpenConnectionAsync(ct);

        // Act
        await using (var rolledBack = await connection.BeginTransactionAsync(ct))
        {
            await using var insert = new NpgsqlCommand("""INSERT INTO "Runs" ("RunId") VALUES ('rolled-back');""", connection, rolledBack);
            _ = await insert.ExecuteNonQueryAsync(ct);
            await rolledBack.RollbackAsync(ct);
        }

        IReadOnlyList<string> beforeCommit;
        await using (var committed = await connection.BeginTransactionAsync(ct))
        {
            await using var insert = new NpgsqlCommand("""INSERT INTO "Runs" ("RunId") VALUES ('committed');""", connection, committed);
            _ = await insert.ExecuteNonQueryAsync(ct);
            await scenario.End(ct);
            beforeCommit = await scenario.Received(2, ct);
            await committed.CommitAsync(ct);
        }

        var afterCommit = await scenario.Received(3, ct);

        // Assert
        beforeCommit.ShouldBe(["catch-up", "runs:end"]);
        afterCommit.ShouldBe(["catch-up", "runs:end", "runs:committed"]);
    }

    [Fact]
    public async Task A_statement_sends_one_notice_for_each_key_however_many_rows_have_it()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);

        // Act
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES ('a'), ('a'), ('a');""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(3, ct);

        // Assert
        received.ShouldBe(["catch-up", "runs:a", "runs:end"]);
    }

    [Fact]
    public async Task An_update_of_many_rows_notifies_every_key_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES ('a'), ('b'), ('c'), ('c');""", ct);

        // Act
        _ = await scenario.Run("""UPDATE "Runs" SET "Note" = 'changed';""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(8, ct);

        // Assert
        received.Take(4).ShouldBeEquivalentTo("catch-up", "runs:a", "runs:b", "runs:c");
        received.Skip(4).Take(3).ShouldBeEquivalentTo("runs:a", "runs:b", "runs:c");
        received.Skip(7).ShouldBe(["runs:end"]);
    }

    [Fact]
    public async Task An_update_that_changes_the_key_notifies_the_old_and_the_new_key()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES ('old');""", ct);

        // Act
        _ = await scenario.Run("""UPDATE "Runs" SET "RunId" = 'new';""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(5, ct);

        // Assert
        received.Take(2).ShouldBe(["catch-up", "runs:old"]);
        received.Skip(2).Take(2).ShouldBeEquivalentTo("runs:old", "runs:new");
        received.Skip(4).ShouldBe(["runs:end"]);
    }

    [Fact]
    public async Task A_delete_notifies_the_key_of_the_deleted_rows()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES ('kept'), ('gone');""", ct);
        _ = await scenario.Received(3, ct);

        // Act
        _ = await scenario.Run("""DELETE FROM "Runs" WHERE "RunId" = 'gone';""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(5, ct);

        // Assert
        received.Skip(3).ShouldBe(["runs:gone", "runs:end"]);
    }

    [Fact]
    public async Task A_null_key_and_an_empty_key_send_a_notice_without_a_key()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);

        // Act
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES (NULL);""", ct);
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES ('');""", ct);
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES (NULL), (''), ('a');""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(6, ct);

        // Assert
        received.Take(3).ShouldBe(["catch-up", "runs", "runs"]);
        received.Skip(3).Take(2).ShouldBeEquivalentTo("runs", "runs:a");
        received.Skip(5).ShouldBe(["runs:end"]);
    }

    [Fact]
    public async Task A_key_of_8000_bytes_sends_a_notice_without_a_key_and_a_shorter_one_is_sent_whole()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);

        // Act
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES (repeat('k', 8000));""", ct);
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES (repeat('k', 7999));""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(4, ct);

        // Assert
        received.ShouldBe(["catch-up", "runs", "runs:" + new string('k', 7999), "runs:end"]);
    }

    [Fact]
    public async Task A_statement_that_changes_no_row_sends_nothing()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);

        // Act
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") SELECT 'none' WHERE false;""", ct);
        _ = await scenario.Run("""UPDATE "Runs" SET "Note" = 'changed' WHERE false;""", ct);
        _ = await scenario.Run("""DELETE FROM "Runs" WHERE false;""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(2, ct);

        // Assert
        received.ShouldBe(["catch-up", "runs:end"]);
    }

    [Fact]
    public async Task More_distinct_keys_than_the_limit_send_one_notice_without_a_key_and_exactly_the_limit_sends_each_key()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct, maxDistinctKeys: 3);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);

        // Act
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES ('a'), ('b'), ('c'), ('d');""", ct);
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES ('e'), ('f'), ('g'), ('g');""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(6, ct);

        // Assert
        received.Take(2).ShouldBe(["catch-up", "runs"]);
        received.Skip(2).Take(3).ShouldBeEquivalentTo("runs:e", "runs:f", "runs:g");
        received.Skip(5).ShouldBe(["runs:end"]);
    }

    [Fact]
    public async Task A_table_without_a_key_column_sends_one_notice_without_a_key_for_a_statement_that_changes_rows()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct, meterFactory: null, "settings");
        _ = await scenario.Run(
            """CREATE TABLE "Settings" ("Name" text PRIMARY KEY, "Value" text NOT NULL);""" + PostgreSqlChangeTriggers.CreateSql("Settings", "settings"),
            ct);

        // Act
        _ = await scenario.Run("""INSERT INTO "Settings" VALUES ('a', '1'), ('b', '2');""", ct);
        _ = await scenario.Run("""UPDATE "Settings" SET "Value" = '3' WHERE false;""", ct);
        _ = await scenario.Run("""UPDATE "Settings" SET "Value" = '3';""", ct);
        _ = await scenario.Run("""DELETE FROM "Settings" WHERE false;""", ct);
        _ = await scenario.Run("""DELETE FROM "Settings";""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(5, ct);

        // Assert
        received.ShouldBe(["catch-up", "settings", "settings", "settings", "runs:end"]);
    }

    [Fact]
    public async Task The_drop_SQL_leaves_no_trigger_and_no_function_and_both_texts_can_run_again()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await RunsTable.Create(DataSource, ct);
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);
        _ = await scenario.Run(PostgreSqlChangeTriggers.CreateSql("Runs", "runs", "RunId"), ct);
        var created = await RunsTable.CountNotifyObjects(DataSource, ct);

        // Act
        _ = await scenario.Run(PostgreSqlChangeTriggers.DropSql("Runs"), ct);
        _ = await scenario.Run(PostgreSqlChangeTriggers.DropSql("Runs"), ct);
        var dropped = await RunsTable.CountNotifyObjects(DataSource, ct);
        _ = await scenario.Run("""INSERT INTO "Runs" ("RunId") VALUES ('unnoticed');""", ct);
        await scenario.End(ct);
        var received = await scenario.Received(2, ct);

        // Assert
        created.ShouldBe((3L, 3L));
        dropped.ShouldBe((0L, 0L));
        received.ShouldBe(["catch-up", "runs:end"]);
    }

    [Fact]
    public async Task The_drop_SQL_for_a_table_that_does_not_exist_does_not_fail()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var command = DataSource.CreateCommand(PostgreSqlChangeTriggers.DropSql("Missing"));

        // Act
        var affected = await command.ExecuteNonQueryAsync(ct);

        // Assert
        affected.ShouldBe(-1);
    }

    [Fact]
    public async Task A_schema_quotes_in_names_and_a_table_name_too_long_for_the_function_name_work()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var table = "Run \"Log\" " + new string('X', 50);
        var quotedTable = "\"App Data\".\"Run \"\"Log\"\" " + new string('X', 50) + "\"";
        await using var scenario = await ChangeListenerScenario.Listening((DataSource, ConnectionString), ct);
        _ = await scenario.Run(
            $"CREATE SCHEMA \"App Data\"; CREATE TABLE {quotedTable} (\"Run \"\"Id\" integer NOT NULL);"
            + PostgreSqlChangeTriggers.CreateSql(table, "runs", "Run \"Id", "App Data"),
            ct);
        var created = await RunsTable.CountNotifyObjects(DataSource, ct);

        // Act
        _ = await scenario.Run($"INSERT INTO {quotedTable} VALUES (7), (8);", ct);
        _ = await scenario.Run($"UPDATE {quotedTable} SET \"Run \"\"Id\" = 9 WHERE \"Run \"\"Id\" = 7;", ct);
        _ = await scenario.Run($"DELETE FROM {quotedTable} WHERE \"Run \"\"Id\" = 8;", ct);
        var received = await scenario.Received(6, ct);
        _ = await scenario.Run(PostgreSqlChangeTriggers.DropSql(table, "App Data"), ct);
        var dropped = await RunsTable.CountNotifyObjects(DataSource, ct);

        // Assert
        received.Skip(1).Take(2).ShouldBeEquivalentTo("runs:7", "runs:8");
        received.Skip(3).Take(2).ShouldBeEquivalentTo("runs:7", "runs:9");
        received.Skip(5).ShouldBe(["runs:8"]);
        created.ShouldBe((3L, 3L));
        dropped.ShouldBe((0L, 0L));
    }
}
