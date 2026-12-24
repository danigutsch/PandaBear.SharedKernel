using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.Time.Testing;
using SharedKernel.CodeAnalysis;

namespace SharedKernel.UmamiRetention.Tests.Integration;

/// <summary>An Umami 3.4.1 database whose clock stands at noon of 24 December 2026, so that a period of 13 months keeps rows from 24 November 2025 on.</summary>
internal sealed class UmamiDatabase
{
    /// <summary>The period in months that the scenarios use.</summary>
    public const int RowMonths = 13;

    /// <summary>The last moment before the first day that stays.</summary>
    public static readonly DateTimeOffset Expired = new(2025, 11, 23, 23, 59, 59, TimeSpan.Zero);

    /// <summary>The first moment that stays.</summary>
    public static readonly DateTimeOffset Kept = new(2025, 11, 24, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The tables in which Umami keeps rows about visits.</summary>
    public static readonly string[] VisitTables =
    [
        "website_event", "session", "event_data", "session_data", "session_link", "revenue", "heatmap_event", "session_replay", "session_replay_saved",
    ];

    private readonly NpgsqlDataSource _dataSource;

    private UmamiDatabase(NpgsqlDataSource dataSource) => _dataSource = dataSource;

    /// <summary>Gets the website that visits belong to unless a test names another id.</summary>
    public Guid Website { get; } = Guid.NewGuid();

    /// <summary>Gets the clock.</summary>
    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 24, 12, 0, 0, TimeSpan.Zero));

    /// <summary>Creates Umami's tables with its own migrations.</summary>
    public static async Task<UmamiDatabase> Migrated(NpgsqlDataSource dataSource, CancellationToken ct)
    {
        await using var resource = typeof(UmamiDatabase).Assembly.GetManifestResourceStream("umami.sql").ShouldNotBeNull();
        using var reader = new StreamReader(resource);
        var database = new UmamiDatabase(dataSource);
        await database.Execute(await reader.ReadToEndAsync(ct), ct);
        return database;
    }

    /// <summary>Creates the job with the scenarios' period.</summary>
    public UmamiRetentionJob Job(int batchRows = UmamiRetentionOptions.DefaultBatchRows) =>
        new(_dataSource, new UmamiRetentionOptions { RowMonths = RowMonths, BatchRows = batchRows }, Clock);

    /// <summary>Records one hit for each of <paramref name="visitors"/> new visitors.</summary>
    public async Task Visitors(int visitors, DateTimeOffset? at, CancellationToken ct, string page = "/tours", Guid? website = null, int eventType = 1)
    {
        for (var visitor = 0; visitor < visitors; visitor++)
        {
            await Hit(Guid.NewGuid(), at, ct, page, website, eventType);
        }
    }

    /// <summary>Records one hit of a visitor, creating the visitor's session on the first one, as Umami does.</summary>
    /// <returns>The event id.</returns>
    public async Task<Guid> Hit(Guid session, DateTimeOffset? at, CancellationToken ct, string page = "/tours", Guid? website = null, int eventType = 1)
    {
        var eventId = Guid.NewGuid();
        await using var command = _dataSource.CreateCommand(
            """
            insert into session (session_id, website_id, browser, os, device, country, region, city, created_at)
            values (@session, @website, 'firefox', 'Linux', 'desktop', 'NZ', 'NZ-WGN', 'Wellington', @at)
            on conflict (session_id) do nothing;
            insert into website_event (event_id, website_id, session_id, visit_id, created_at, url_path, url_query, referrer_domain, gclid, event_type)
            values (@event, @website, @session, @session, @at, @page, 'email=visitor', 'search.example', 'click', @type);
            """);
        command.Parameters.AddWithValue("session", session);
        command.Parameters.AddWithValue("website", website ?? Website);
        command.Parameters.AddWithValue("event", eventId);
        command.Parameters.AddWithValue("page", page);
        command.Parameters.AddWithValue("type", eventType);
        command.Parameters.Add(new NpgsqlParameter("at", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = at.HasValue ? at.Value : DBNull.Value });
        await command.ExecuteNonQueryAsync(ct);
        return eventId;
    }

    /// <summary>Records a hit together with a row in every other table that Umami keeps about a visit.</summary>
    public async Task HitWithDetails(Guid session, DateTimeOffset at, CancellationToken ct)
    {
        var eventId = await Hit(session, at, ct);
        await using var command = _dataSource.CreateCommand(
            """
            insert into event_data (event_data_id, website_id, website_event_id, data_key, data_type, created_at) values (gen_random_uuid(), @website, @event, 'plan', 1, @at);
            insert into session_data (session_data_id, website_id, session_id, data_key, data_type, created_at) values (gen_random_uuid(), @website, @session, @key, 1, @at);
            insert into session_link (website_id, session_id, distinct_id, created_at) values (@website, @session, @key, @at);
            insert into revenue (revenue_id, website_id, session_id, event_id, event_name, currency, revenue, created_at) values (gen_random_uuid(), @website, @session, @event, 'order', 'NZD', 10, @at);
            insert into heatmap_event (heatmap_event_id, website_id, session_id, visit_id, url_path, event_type, created_at) values (gen_random_uuid(), @website, @session, @event, '/tours', 1, @at);
            insert into session_replay (replay_id, website_id, session_id, visit_id, chunk_index, events, event_count, started_at, ended_at, created_at)
            values (gen_random_uuid(), @website, @session, @event, 0, '\x00', 1, @at, @at, @at);
            insert into session_replay_saved (saved_replay_id, name, website_id, visit_id, created_at) values (gen_random_uuid(), 'saved', @website, @event, @at);
            """);
        command.Parameters.AddWithValue("website", Website);
        command.Parameters.AddWithValue("session", session);
        command.Parameters.AddWithValue("event", eventId);
        command.Parameters.AddWithValue("key", eventId.ToString("N"));
        command.Parameters.AddWithValue("at", at);
        await command.ExecuteNonQueryAsync(ct);
    }

    /// <summary>Counts the rows of each visit table.</summary>
    public async Task<Dictionary<string, long>> RowsPerTable(CancellationToken ct)
    {
        var rows = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var table in VisitTables)
        {
            rows[table] = await Count(table, ct);
        }

        return rows;
    }

    /// <summary>Reads the totals in a fixed order.</summary>
    public async Task<DailyTotal[]> Totals(CancellationToken ct)
    {
        await using var command = _dataSource.CreateCommand(
            "select day, website_id, url_path, referrer_domain, country, device, views from umami_retention.daily_total order by day, url_path nulls last, website_id, views");
        await using var reader = await command.ExecuteReaderAsync(ct);
        var totals = new List<DailyTotal>();
        while (await reader.ReadAsync(ct))
        {
            totals.Add(new DailyTotal(
                await reader.GetFieldValueAsync<DateOnly>(0, ct),
                await reader.GetFieldValueAsync<Guid>(1, ct),
                reader.GetValue(2) as string,
                reader.GetValue(3) as string,
                reader.GetValue(4) as string,
                reader.GetValue(5) as string,
                await reader.GetFieldValueAsync<long>(6, ct)));
        }

        return [.. totals];
    }

    /// <summary>Makes storing a total of <paramref name="day"/> fail, as a full disk or a lost connection would.</summary>
    public async Task FailTotalsOf(string day, CancellationToken ct)
    {
        await Execute(
            $"""
            create function refuse_total() returns trigger language plpgsql as $$ begin raise exception 'injected failure'; end $$;
            create trigger refuse_total before insert on umami_retention.daily_total for each row when (new.day = '{day}') execute function refuse_total();
            """,
            ct);
    }

    /// <summary>Lets totals be stored again.</summary>
    public async Task RepairTotals(CancellationToken ct) => await Execute("drop trigger refuse_total on umami_retention.daily_total", ct);

    /// <summary>Runs a statement of the test.</summary>
    [SuppressMessage(RuleCategories.Security, RuleIds.CA2100, Justification = "The statements are constants of the tests and of Umami's migrations.")]
    public async Task Execute(string sql, CancellationToken ct)
    {
        await using var command = _dataSource.CreateCommand(sql);
        await command.ExecuteNonQueryAsync(ct);
    }

    [SuppressMessage(RuleCategories.Security, RuleIds.CA2100, Justification = "The table names are the constants of VisitTables.")]
    private async Task<long> Count(string table, CancellationToken ct)
    {
        await using var command = _dataSource.CreateCommand($"select count(*) from {table}");
        return await command.ExecuteScalarAsync(ct) is long count ? count : throw new InvalidOperationException($"{table} has no count.");
    }
}
