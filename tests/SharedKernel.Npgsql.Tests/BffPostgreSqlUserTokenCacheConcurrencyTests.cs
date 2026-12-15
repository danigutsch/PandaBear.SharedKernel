using SharedKernel.AspNetCore.Authentication.Bff.Npgsql;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests the conditional writes and deletes of the BFF token cache against a table of the distributed cache layout.</summary>
/// <param name="fixture">The shared PostgreSQL test server fixture that supplies the per-test database.</param>
public sealed class BffPostgreSqlUserTokenCacheConcurrencyTests(PostgreSqlTestServerFixture fixture)
    : PostgreSqlDatabaseTestBase(fixture)
{
    private const string Key = "user-token:synthetic-session";
    private static readonly byte[] Original = [1, 2, 3, 4];
    private static readonly byte[] Refreshed = [1, 2, 3, 5];
    private static readonly byte[] Competing = [1, 2, 3, 6];

    private TokenCacheTable Table => new(DataSource);

    [Fact]
    public async Task Replacement_keeps_the_absolute_expiry_and_drops_the_sliding_one()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var concurrency = await Table.Create(ct);
        var expiry = TokenCacheTable.Truncated(TimeProvider.System.GetUtcNow().AddHours(1));
        await Table.Insert(Key, Original, expiry.AddMinutes(-10), sliding: 600, ct);

        // Act
        var replaced = await concurrency.TryReplace(Key, Original, Refreshed, expiry, ct);
        var row = await Table.Read(Key, ct);

        // Assert
        replaced.ShouldBeTrue();
        var persisted = row.ShouldNotBeNull();
        persisted.Value.ShouldBe(Refreshed);
        persisted.ExpiresAt.ShouldBe(expiry);
        persisted.AbsoluteExpiration.ShouldBe(expiry);
        persisted.HasSliding.ShouldBeFalse();
    }

    [Fact]
    public async Task A_stale_write_and_delete_leave_newer_bytes_and_a_matching_delete_removes_them()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var concurrency = await Table.Create(ct);
        var expiry = TokenCacheTable.Truncated(TimeProvider.System.GetUtcNow().AddHours(1));
        await Table.Insert(Key, Refreshed, expiry, sliding: null, ct);

        // Act
        var replaced = await concurrency.TryReplace(Key, Original, Competing, expiry, ct);
        var staleDelete = await concurrency.TryRemove(Key, Original, ct);
        var retained = await Table.Read(Key, ct);
        var matchingDelete = await concurrency.TryRemove(Key, Refreshed, ct);
        var removed = await Table.Read(Key, ct);

        // Assert
        replaced.ShouldBeFalse();
        staleDelete.ShouldBeFalse();
        retained.ShouldNotBeNull().Value.ShouldBe(Refreshed);
        matchingDelete.ShouldBeTrue();
        removed.ShouldBeNull();
    }

    [Fact]
    public async Task Replacement_requires_a_live_existing_row_and_a_future_expiry()
    {
        // Arrange
        const string expiredKey = "user-token:synthetic-expired";
        const string missingKey = "user-token:synthetic-missing";
        var ct = TestContext.Current.CancellationToken;
        var concurrency = await Table.Create(ct);
        var now = TokenCacheTable.Truncated(TimeProvider.System.GetUtcNow());
        await Table.Insert(Key, Original, now.AddHours(1), sliding: null, ct);
        await Table.Insert(expiredKey, Original, now.AddHours(-1), sliding: null, ct);

        // Act
        var replacedWithPastExpiry = await concurrency.TryReplace(Key, Original, Refreshed, now.AddHours(-1), ct);
        var replacedExpiredRow = await concurrency.TryReplace(expiredKey, Original, Refreshed, now.AddHours(1), ct);
        var replacedMissingRow = await concurrency.TryReplace(missingKey, Original, Refreshed, now.AddHours(1), ct);
        var removedMissingRow = await concurrency.TryRemove(missingKey, Original, ct);
        var retained = await Table.Read(Key, ct);
        var expired = await Table.Read(expiredKey, ct);

        // Assert
        replacedWithPastExpiry.ShouldBeFalse();
        replacedExpiredRow.ShouldBeFalse();
        replacedMissingRow.ShouldBeFalse();
        removedMissingRow.ShouldBeFalse();
        retained.ShouldNotBeNull().Value.ShouldBe(Original);
        expired.ShouldNotBeNull().Value.ShouldBe(Original);
    }

    [Fact]
    public async Task Concurrent_instances_replace_the_same_read_only_once()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var first = await Table.Create(ct);
        await using var secondSource = NpgsqlDataSource.Create(ConnectionString);
        var second = new PostgreSqlUserTokenCacheConcurrency(secondSource, "bff", "tickets");
        var expiry = TokenCacheTable.Truncated(TimeProvider.System.GetUtcNow().AddHours(1));
        await Table.Insert(Key, Original, expiry, sliding: null, ct);

        // Act
        var replaced = await Task.WhenAll(
            first.TryReplace(Key, Original, Refreshed, expiry, ct),
            second.TryReplace(Key, Original, Competing, expiry, ct));
        var stored = await Table.Read(Key, ct);

        // Assert
        replaced.Count(static success => success).ShouldBe(1);
        stored.ShouldNotBeNull().Value.ShouldBe(replaced[0] ? Refreshed : Competing);
    }

    [Fact]
    public async Task An_entry_with_empty_protected_bytes_can_be_removed_by_its_exact_value()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var concurrency = await Table.Create(ct);
        await Table.Insert(Key, [], TokenCacheTable.Truncated(TimeProvider.System.GetUtcNow().AddHours(1)), sliding: null, ct);

        // Act
        var removed = await concurrency.TryRemove(Key, ReadOnlyMemory<byte>.Empty, ct);
        var remaining = await Table.Read(Key, ct);

        // Assert
        removed.ShouldBeTrue();
        remaining.ShouldBeNull();
    }

    [Fact]
    public async Task A_table_name_that_looks_like_SQL_is_quoted_not_executed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var create = DataSource.CreateCommand("CREATE SCHEMA bff; CREATE TABLE bff.tickets(id text);");
        await create.ExecuteNonQueryAsync(ct);
        var concurrency = new PostgreSqlUserTokenCacheConcurrency(DataSource, "bff", "tickets; DROP TABLE bff.tickets");

        // Act
        Func<Task> remove = async () => await concurrency.TryRemove(Key, Original, ct);
        var failure = await remove.ShouldThrow<PostgresException>();
        await using var count = DataSource.CreateCommand("SELECT count(*) FROM information_schema.tables WHERE table_name = 'tickets'");
        var tables = (long)(await count.ExecuteScalarAsync(ct))!;

        // Assert
        failure.SqlState.ShouldBe(PostgresErrorCodes.UndefinedTable);
        tables.ShouldBe(1);
    }

}
