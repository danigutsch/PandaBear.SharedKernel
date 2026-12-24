namespace SharedKernel.UmamiRetention;

/// <summary>The statements of a run. Each is a transaction of its own.</summary>
internal static class UmamiRetentionSql
{
    /// <summary>Takes the lock that a second run fails to get, without waiting.</summary>
    public const string TryLock = "select pg_try_advisory_lock(@key)";

    /// <summary>Gives the lock back.</summary>
    public const string Unlock = "select pg_advisory_unlock(@key)";

    /// <summary>Tells whether the totals table exists, so a role that may not create a schema can run once somebody else created it.</summary>
    public const string TotalsExist = $"select to_regclass('{UmamiDailyTotals.SchemaName}.{UmamiDailyTotals.TableName}') is not null";

    /// <summary>
    /// Creates the totals table. It has no unique key: rows that arrive late for a day that is already processed get a total of their own,
    /// which obeys the minimum by itself.
    /// </summary>
    public const string CreateTotals =
        $"""
        create schema if not exists {UmamiDailyTotals.SchemaName};
        create table if not exists {UmamiDailyTotals.SchemaName}.{UmamiDailyTotals.TableName} (
            day date not null,
            website_id uuid not null,
            url_path text,
            referrer_domain text,
            country text,
            device text,
            views bigint not null
        );
        create index if not exists {UmamiDailyTotals.TableName}_website_id_day_idx
            on {UmamiDailyTotals.SchemaName}.{UmamiDailyTotals.TableName} (website_id, day);
        """;

    /// <summary>
    /// Takes the oldest day with an expired event and one website, link or pixel that has it, deletes the events of whole pages of it with
    /// their event data, and stores the totals of exactly the deleted rows. One statement does both, so a failure undoes both, and a row that
    /// arrives meanwhile is neither deleted nor missed. Pages are taken until the row limit is reached. Custom events (type 2) and performance
    /// rows (type 5) are no views, as in Umami's own statistics. The first answer is whether there was such a day.
    /// </summary>
    public const string AggregateAndDelete =
        $"""
        with batch as materialized (
            select website_id, date_trunc('day', created_at, 'UTC') as day_start
            from website_event
            where created_at < @cutoff
            order by created_at
            limit 1
        ),
        page as (
            select url_path
            from (
                select split_part(e.url_path, '?', 1) as url_path,
                       sum(count(*)) over (order by split_part(e.url_path, '?', 1)) - count(*) as rows_before
                from batch b
                join website_event e
                  on e.website_id = b.website_id and e.created_at >= b.day_start and e.created_at < b.day_start + interval '24 hours'
                group by split_part(e.url_path, '?', 1)
            ) as pages
            where rows_before < @rows
        ),
        expired as (
            delete from website_event e
            using batch b, page
            where e.website_id = b.website_id and e.created_at >= b.day_start and e.created_at < b.day_start + interval '24 hours'
              and split_part(e.url_path, '?', 1) = page.url_path
            returning e.event_id, e.session_id, e.event_type, page.url_path, nullif(e.referrer_domain, '') as referrer_domain
        ),
        expired_data as (
            delete from event_data d
            using expired
            where d.website_event_id = expired.event_id
            returning 1
        ),
        combination as (
            select e.url_path, e.referrer_domain, s.country, s.device,
                   count(*) as views, array_agg(distinct e.session_id) as visitors
            from expired e
            left join "session" s on s.session_id = e.session_id
            where e.event_type not in (2, 5)
            group by e.url_path, e.referrer_domain, s.country, s.device
        ),
        small as (
            select views, visitors from combination where cardinality(visitors) < @minimum
        ),
        stored as (
            insert into {UmamiDailyTotals.SchemaName}.{UmamiDailyTotals.TableName}
                (day, website_id, url_path, referrer_domain, country, device, views)
            select (b.day_start at time zone 'UTC')::date, b.website_id, c.url_path, c.referrer_domain, c.country, c.device, c.views
            from batch b, combination c
            where cardinality(c.visitors) >= @minimum
            union all
            select (b.day_start at time zone 'UTC')::date, b.website_id, null, null, null, null, sum(small.views)::bigint
            from batch b, small
            group by b.day_start, b.website_id
            having (select count(distinct visitor) from small, unnest(small.visitors) as visitor) >= @minimum
            returning views
        )
        select (select count(*) from batch),
               (select count(*) from expired) + (select count(*) from expired_data),
               coalesce((select sum(views) from stored), 0)::bigint,
               (select count(*) from small)
        """;

    /// <summary>
    /// The deletes that need no total, in the order they run. Each answers how many rows it deleted and how many of them had no date. Events
    /// without a date come first, with their event data: no day can count them, and they would otherwise stay for ever. A saved
    /// replay goes with its recording. A session goes last, and only when no event, session data or revenue refers to it any more, because one
    /// session holds the events of many days.
    /// </summary>
    public static readonly string[] Deletes =
    [
        """
        with undated as (
            delete from website_event
            where ctid = any(array(select ctid from website_event where created_at is null limit @rows))
            returning event_id
        ),
        undated_data as (
            delete from event_data d
            using undated
            where d.website_event_id = undated.event_id
            returning 1
        ),
        gone as (
            select (select count(*) from undated) + (select count(*) from undated_data) as rows
        )
        select rows, rows from gone
        """,
        """
        with expired as (
            delete from event_data
            where ctid = any(array(select ctid from event_data where created_at < @cutoff or created_at is null limit @rows))
            returning created_at
        )
        select count(*), count(*) filter (where created_at is null) from expired
        """,
        """
        with expired as (
            delete from session_data
            where ctid = any(array(select ctid from session_data where created_at < @cutoff or created_at is null limit @rows))
            returning created_at
        )
        select count(*), count(*) filter (where created_at is null) from expired
        """,
        """
        with expired as (
            delete from session_link
            where ctid = any(array(select ctid from session_link where created_at < @cutoff or created_at is null limit @rows))
            returning created_at
        )
        select count(*), count(*) filter (where created_at is null) from expired
        """,
        """
        with expired as (
            delete from revenue
            where ctid = any(array(select ctid from revenue where created_at < @cutoff or created_at is null limit @rows))
            returning created_at
        )
        select count(*), count(*) filter (where created_at is null) from expired
        """,
        """
        with expired as (
            delete from heatmap_event
            where ctid = any(array(select ctid from heatmap_event where created_at < @cutoff or created_at is null limit @rows))
            returning created_at
        )
        select count(*), count(*) filter (where created_at is null) from expired
        """,
        """
        with expired as (
            delete from session_replay
            where ctid = any(array(select ctid from session_replay where created_at < @cutoff or created_at is null limit @rows))
            returning created_at
        )
        select count(*), count(*) filter (where created_at is null) from expired
        """,
        """
        with expired as (
            delete from session_replay_saved
            where ctid = any(array(
                select s.ctid from session_replay_saved s
                where s.created_at < @cutoff or s.created_at is null
                   or not exists (select from session_replay r where r.website_id = s.website_id and r.visit_id = s.visit_id)
                limit @rows))
            returning created_at
        )
        select count(*), count(*) filter (where created_at is null) from expired
        """,
        """
        with expired as (
            delete from "session"
            where ctid = any(array(
                select s.ctid from "session" s
                where (s.created_at < @cutoff or s.created_at is null)
                  and not exists (select from website_event e where e.session_id = s.session_id)
                  and not exists (select from session_data d where d.session_id = s.session_id)
                  and not exists (select from revenue r where r.session_id = s.session_id)
                limit @rows))
            returning created_at
        )
        select count(*), count(*) filter (where created_at is null) from expired
        """,
    ];
}
