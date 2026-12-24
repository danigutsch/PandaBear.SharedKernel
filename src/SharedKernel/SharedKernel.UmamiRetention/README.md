# SharedKernel.UmamiRetention

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Enforces a storage period on the PostgreSQL database of a self-hosted [Umami](https://umami.is): rows older than the period become
anonymous daily totals and are deleted. It is the engine of the
[`umami-retention` command](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/tools/SharedKernel.UmamiRetention.Tool/README.md),
which a scheduler runs; use the library to run the job from a host of your own.

```csharp
await using var dataSource = NpgsqlDataSource.Create(connectionString);
var job = new UmamiRetentionJob(dataSource, new UmamiRetentionOptions { RowMonths = 13 }, TimeProvider.System);
var report = await job.Run(ct);
```

`UmamiRetentionReport` holds counts only. `UmamiRetentionException` means that the run refused to start: another run is in progress, or the
database does not have the supported layout. Database failures surface as `NpgsqlException`.

## What the totals hold

The table `umami_retention.daily_total` holds one count of views for a combination of:

| Column | Content |
| --- | --- |
| `day` | The day in UTC. |
| `website_id` | The website, or the link or pixel that recorded the hit. |
| `url_path` | The page without its query string; null in a remainder. |
| `referrer_domain` | The referring site; null when there was none. |
| `country` | The visitor's country; null when it is unknown. |
| `device` | The device type, such as `desktop`; null when it is unknown. |
| `views` | Page views, link hits or pixel hits. Custom events and performance rows are deleted without a count. |

Read it with `sum(views)` and `group by`: a day can hold more than one row for a combination or a remainder, for example when rows with an old
timestamp arrive after the day was processed.

## Why the totals are no longer personal data

- No row carries a session, a visit, an identifier of the visitor, a city, a region, a browser, a query string or a click id, and nothing
  links two rows to the same visitor.
- A combination is stored only when at least `MinimumVisitors` different visitors (default 5) share it on that day. Visitors are counted by
  Umami's session id, so one person who reloads a page often does not become a group.
- The smaller combinations of a batch are added up into one remainder without page, referrer, country and device, which is stored only when it
  obeys the same minimum. Otherwise they are dropped.
- The rows that the totals come from are deleted in the same statement, so nothing is left to compare them with. Backups that still hold
  those rows need a period too.

A site whose own page addresses name a person shows such an address when enough visitors opened it. Whether the totals are anonymous for a
given site is the operator's assessment.

## The two periods

The operator's privacy notice names both: how long rows about visits stay (`RowMonths`), and that anonymous daily totals are kept without a
limit. See [Privacy and consent](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/docs/privacy-and-consent.md#storage-periods-of-web-analytics).

## How a run works

1. It takes a PostgreSQL advisory lock and refuses to run beside another run.
2. It compares the tables and columns it relies on with the first schema of the connection's search path. A missing column, or an unknown table
   with a `session_id`, `visit_id` or `website_event_id` column, stops the run before anything changes.
3. It creates the schema `umami_retention` with the totals table when it is missing. Umami's `prisma migrate deploy` applies its
   own migration files to its own schema and does not look at this one.
4. For the oldest day before the cutoff and one website, it deletes the events of whole pages, up to about `BatchRows` rows, and stores their
   totals. One statement does both, so either both happen or neither does. It repeats this until no such day is left.
5. It deletes the other rows about visits by their own date, at most `BatchRows` in each transaction: event data, session data, session links,
   revenue, heatmap events, session replays and saved replays, whether or not their id belongs to a website. A saved replay whose recording
   is gone goes too.
6. It deletes sessions that began before the cutoff and that no event, session data or revenue refers to. Umami keeps one session id
   for up to a month, so a session stays while it has newer events.

The cutoff is the start of the UTC day that lies `RowMonths` months before today. Rows of that day and later stay untouched. **Rows without a
date are deleted** by every run and counted as `UndatedRowsDeleted`: Umami always writes a date and its reports never show a row
without one, and such a row would otherwise stay for ever.

A failure undoes only the batch it happens in. The next run continues with the rest, and a run with nothing to do changes nothing.

## Limits

- The supported layout is that of Umami 3.4. ClickHouse, which Umami can use instead of these tables, is not supported.
- Umami's own reports cover only the rows that remain. The totals are for SQL or a dashboard of the operator's.
- The largest transaction is one page of one day on one website, because splitting it would count its groups in parts.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.UmamiRetention`. C# namespace and assembly: `SharedKernel.UmamiRetention`. It depends on
`PandaBear.SharedKernel.Npgsql`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private
feed. This README does not imply availability on nuget.org.
