# SharedKernel.ChangeSignals.Npgsql

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Change signals from PostgreSQL. Triggers send a `NOTIFY` notice with the key of each changed row, and a hosted listener turns
every notice into a signal of [`SharedKernel.ChangeSignals`](../SharedKernel.ChangeSignals/README.md). Pages and workers
subscribe to `IChangeSignals` and load their data again when it changed, in every process that listens, instead of polling.

Use it when the data lives in PostgreSQL and more than one process, or code that does not go through your application, changes
it. For one process that knows about every change itself, `AddInMemoryChangeSignals` of the contract package is enough.

## Triggers in a migration

`PostgreSqlChangeTriggers.CreateSql` writes the SQL. Call it once, for example in a scratch test that prints the result, and
paste the text into the migration as a literal. Do not call it from the migration: a migration that already ran must not change
when a later version of this package writes different SQL.

```csharp
var up = PostgreSqlChangeTriggers.CreateSql("Runs", "runs", "RunId");
var down = PostgreSqlChangeTriggers.DropSql("Runs");
```

```csharp
protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
    """
    CREATE OR REPLACE FUNCTION "Runs_insert_notify"() RETURNS trigger LANGUAGE plpgsql AS $change_signal$
    DECLARE
        payloads text[];
    BEGIN
        SELECT array_agg(payload) INTO payloads
        FROM (
            SELECT DISTINCT CASE WHEN octet_length(change_key) < 8000 THEN change_key ELSE '' END AS payload
            FROM (SELECT "RunId"::text AS change_key FROM new_rows) AS changed
            LIMIT 101
        ) AS distinct_payloads;
        IF payloads IS NULL THEN
            RETURN NULL;
        END IF;
        IF cardinality(payloads) > 100 THEN
            PERFORM pg_catalog.pg_notify('runs', '');
        ELSE
            PERFORM pg_catalog.pg_notify('runs', payload) FROM unnest(payloads) AS payload;
        END IF;
        RETURN NULL;
    END;
    $change_signal$;
    CREATE OR REPLACE TRIGGER "Runs_insert_notify" AFTER INSERT ON "Runs" REFERENCING NEW TABLE AS new_rows FOR EACH STATEMENT EXECUTE FUNCTION "Runs_insert_notify"();
    -- the same pair follows for UPDATE and for DELETE
    """);

protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(
    """
    DROP TRIGGER IF EXISTS "Runs_insert_notify" ON "Runs";
    DROP TRIGGER IF EXISTS "Runs_update_notify" ON "Runs";
    DROP TRIGGER IF EXISTS "Runs_delete_notify" ON "Runs";
    DROP FUNCTION IF EXISTS "Runs_insert_notify"();
    DROP FUNCTION IF EXISTS "Runs_update_notify"();
    DROP FUNCTION IF EXISTS "Runs_delete_notify"();
    """);
```

What the triggers do:

- A table gets three statement-level `AFTER` triggers, for `INSERT`, `UPDATE` and `DELETE`, each with a function of the same
  name: the table name followed by `_insert_notify`, `_update_notify` or `_delete_notify`. A table name too long for that is
  cut and gets eight hexadecimal digits of a hash of the whole name, so the name stays within the 63 bytes of PostgreSQL.
- A statement sends one notice for each distinct key among the rows it changed, however many rows have that key. An `UPDATE`
  that changes the key sends the old and the new key.
- A statement that changes no row sends nothing.
- The payload is the key column cast to text, and never row data. The payload is empty, which subscribers read as "every key of
  this channel", when the table has no key column, the key is `NULL` or an empty text, the key is 8000 bytes or longer (the
  limit of a `NOTIFY` payload), or one statement changed more distinct keys than `maxDistinctKeys` (100 unless you pass another
  number).
- Notices are sent when the transaction commits and not at all when it rolls back. PostgreSQL folds equal notices of one
  transaction into one.
- Table, column and schema names are always quoted, so the mixed-case names of Entity Framework Core work. The channel must be
  an unquoted identifier without upper-case letters, at most 63 bytes: `LISTEN Runs` listens on `runs`, while
  `pg_notify('Runs', ...)` notifies `Runs`, so a mixed-case channel would never be heard.
- `CREATE OR REPLACE` and `DROP ... IF EXISTS` make both texts safe to run again. `CREATE OR REPLACE TRIGGER` needs
  PostgreSQL 14 or later.
- `TRUNCATE` is not covered: it sends nothing. Delete the rows, or send `SELECT pg_notify('runs', '')` yourself after a
  `TRUNCATE`.
- PostgreSQL does not allow transition tables on a partition or an inheritance child, so create the triggers on the partitioned
  parent table.

## Listener

```csharp
builder.Services.AddPostgreSqlChangeSignals(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("app")!;
    options.Channels.Add("runs");
});
```

The call registers the `ChangeSignalHub` for the channels, as itself and as `IChangeSignals`, and `PostgreSqlChangeListener` as
a hosted service. A second call, or a call next to `AddInMemoryChangeSignals`, throws `InvalidOperationException`. Invalid
options throw `ArgumentException` at registration; the message never repeats the connection string.

The listener builds its own data source from the connection string, opens one connection without a pool, runs `LISTEN` on
every channel and waits. A notice becomes `ChangeSignal.Changed(new ChangeTopic(channel, key))`; an empty payload becomes a
topic without a key.

### Catch-up

Notices that are sent while nobody listens are lost. So after every successful connect, the first one included, the listener
publishes `ChangeSignal.CatchUp`: "changes may have been missed, load everything again". It reaches every subscriber, also one
that subscribed before the first connection was up.

### Keepalive

A connection that only waits does not notice that the server or the network went away. `Keepalive` (30 seconds unless you
change it, rounded up to whole seconds) makes Npgsql check the idle connection, so a dead one fails and is replaced.
`TimeSpan.Zero` switches the check off; a silent loss is then only found by the TCP keepalive of the operating system.

### When the database is away

A failure to connect, a wrong password, a connection that the server ended (such as SQLSTATE `57P01` after
`pg_terminate_backend` or a failover) and every other ordinary failure are logged as `ChangeListenerDisconnected` and counted.
The listener then waits and connects again. The wait starts at `ReconnectBaseDelay`, doubles with every failed attempt up to
`ReconnectMaxDelay`, and is shortened by a random share of up to half so that many hosts do not reconnect at the same moment.
A successful connect starts the series again. No failure ends the listener or stops the host: the application keeps running
without live updates and gets a catch-up when the database is back. Only the shutdown of the host ends the listener.

Subscribers hear nothing while the database is away. A page that must not show stale data for long keeps a slow fallback
refresh of its own.

## Options

| Option | Default | Meaning |
| --- | --- | --- |
| `ConnectionString` | none (required) | The database to listen on |
| `Channels` | none (at least one) | Channels to listen on; unquoted identifiers without upper-case letters |
| `Keepalive` | 30 seconds | How often the idle connection is checked; zero switches it off |
| `WaitTimeout` | 1 minute | Length of one wait for notices; the next wait starts at once |
| `ReconnectBaseDelay` | 1 second | Delay before the first new attempt to connect |
| `ReconnectMaxDelay` | 30 seconds | Longest delay between two attempts |
| `SubscriberQueueCapacity` | 64 | Signals that wait for one subscriber before they become one catch-up |

## Telemetry

Meter `SharedKernel.ChangeSignals.Npgsql` with the counters `sharedkernel.changesignals.notices` (by channel),
`sharedkernel.changesignals.reconnects` (by `error.type`) and `sharedkernel.changesignals.catchups`. The log events are
`ChangeListenerConnected` (3201, information) and `ChangeListenerDisconnected` (3202, warning, with the exception type, the
SQLSTATE and the attempt number). No log record or metric carries a payload, the connection string or an exception message. See
the [telemetry standard](../../../docs/telemetry.md).
