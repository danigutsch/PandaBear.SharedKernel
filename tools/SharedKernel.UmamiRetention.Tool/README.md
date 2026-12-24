# PandaBear.SharedKernel.UmamiRetention.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Enforces a storage period on the PostgreSQL database of a self-hosted [Umami](https://umami.is). The command turns the rows
of every day older than the period into anonymous daily totals, deletes those rows from every table that holds data about visits,
prints one summary line and exits. Umami has no storage period of its own: without this command, or another one, it keeps every row for ever.

The command is a wrapper over the
[`PandaBear.SharedKernel.UmamiRetention`](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.UmamiRetention/README.md)
engine, whose README describes the totals, why they are anonymous, and the order of the work.

**The deleted rows cannot be brought back.** Take a backup before the first run, and give backups a period too: a backup that is older
than the period still holds the rows.

## Prerequisites

- The tables of Umami 3.4 on PostgreSQL. The command compares the tables and columns that it relies on before it changes anything, and
  refuses a database that lacks one or that has an unknown table with rows about visits. Run it again after each Umami upgrade.
- A direct connection to the server. A proxy that pools transactions, such as PgBouncer in transaction mode, breaks the lock that keeps
  two runs apart.

## Installation

Install a validated candidate from a trusted feed. Add the feed to `NuGet.Config`, map `PandaBear.SharedKernel.*` to it, and map every
other package, for example `*`, to the existing source.

```text
dotnet tool install --tool-path /opt/umami-retention PandaBear.SharedKernel.UmamiRetention.Tool --version <validated-candidate-version>
```

## Usage

```text
umami-retention run --row-months 13                                             # connection from the environment
umami-retention run --row-months 13 --connection-file /run/secrets/umami-db     # connection from a file
umami-retention run --row-months 13 --minimum-visitors 10 --batch-rows 5000
```

| Option | Meaning |
| --- | --- |
| `--row-months <months>` | Required. Whole months that rows stay, at least 1. It has no default, because the operator's privacy notice names the same period. |
| `--minimum-visitors <count>` | The least number of different visitors that a daily total may describe, at least 2. Default 5. |
| `--batch-rows <count>` | Rows after which a transaction takes no further page or row. Default 10000. One page of one day is never split. |
| `--connection-file <file>` | File that holds the connection string. Without it the command reads `UMAMI_RETENTION_CONNECTION_STRING`. |

The connection string is in [Npgsql's form](https://www.npgsql.org/doc/connection-string-parameters.html), such as
`Host=db;Database=umami;Username=umami_retention;Password=...`, not the `postgresql://` address of Umami's `DATABASE_URL`. There is no
option for it, because arguments show up in process lists. Prefer the file, readable only by the account that runs the command. When Umami's
tables are in a schema other than `public`, add `Search Path=<schema>`.

A command line that starts with `[diagram]` prints how it parses instead of running.

## Output and exit codes

A successful run writes one line to standard output, with counts only:

```text
cutoff=2030-01-15 rows_aggregated=1200 rows_deleted=4100 combinations_suppressed=37 undated_rows_deleted=0
```

| Count | Meaning |
| --- | --- |
| `cutoff` | The first day, in UTC, whose rows stay. |
| `rows_aggregated` | Page views, link hits and pixel hits that the stored totals count. |
| `rows_deleted` | Rows deleted from all tables together. |
| `combinations_suppressed` | Combinations of one day with fewer visitors than the minimum. |
| `undated_rows_deleted` | The part of `rows_deleted` that had no date. |

| Exit code | Meaning |
| --- | --- |
| 0 | Every day before the cutoff is processed. |
| 1 | The command line is invalid, or the run was canceled. |
| 2 | The run did not start or stopped: no usable connection, an unsupported layout, another run in progress, or a statement that the database refused. |

A failed run writes the reason to standard error, never a row or the connection string. Batches that were finished stay finished, and the next
run continues with the rest.

## Database rights

A role of its own needs to read and delete the visit tables, and to create the schema `umami_retention` once:

```sql
create role umami_retention login password '...';
grant create on database umami to umami_retention;
grant usage on schema public to umami_retention;
grant select, delete on website_event, session, event_data, session_data, session_link, revenue, heatmap_event,
    session_replay, session_replay_saved to umami_retention;
```

After the first run, `revoke create on database umami from umami_retention` leaves it with less. The role owns the totals; grant
`usage` on the schema and `select` on `umami_retention.daily_total` to whoever reads them.

## Scheduling

Run it once a day. The run takes whole days in UTC and calendar months, which differ in length, so a row can stay up to five days past its
period. When the notice names a hard limit, pass one month less than it.

When the command is not scheduled, or fails unnoticed, rows about visits stay without a limit and the notice is not true. Let the
scheduler report an exit code other than 0.

With cron, in the crontab of an account of its own (cron mails what the command writes):

```text
17 3 * * * /opt/umami-retention/umami-retention run --row-months 13 --connection-file /etc/umami-retention/connection
```

With a systemd timer, where the credential reaches only this service:

```ini
# /etc/systemd/system/umami-retention.service
[Service]
Type=oneshot
DynamicUser=yes
LoadCredential=connection:/etc/umami-retention/connection
ExecStart=/opt/umami-retention/umami-retention run --row-months 13 --connection-file %d/connection

# /etc/systemd/system/umami-retention.timer
[Timer]
OnCalendar=*-*-* 03:17:00 UTC
Persistent=true

[Install]
WantedBy=timers.target
```

As a container job, build an image that holds the tool:

```dockerfile
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS tool
COPY NuGet.Config .
RUN dotnet tool install --tool-path /tool PandaBear.SharedKernel.UmamiRetention.Tool --version <validated-candidate-version>

FROM mcr.microsoft.com/dotnet/runtime:11.0
COPY --from=tool /tool /tool
USER $APP_UID
ENTRYPOINT ["/tool/umami-retention"]
```

and schedule it, here with Kubernetes:

```yaml
apiVersion: batch/v1
kind: CronJob
metadata:
  name: umami-retention
spec:
  schedule: "17 3 * * *"
  concurrencyPolicy: Forbid
  jobTemplate:
    spec:
      template:
        spec:
          restartPolicy: Never
          containers:
            - name: umami-retention
              image: registry.example/umami-retention@sha256:<digest>
              args: ["run", "--row-months", "13", "--connection-file", "/run/secrets/umami/connection"]
              volumeMounts:
                - name: connection
                  mountPath: /run/secrets/umami
                  readOnly: true
          volumes:
            - name: connection
              secret:
                secretName: umami-retention
```

## Package identity and availability

Package ID: `PandaBear.SharedKernel.UmamiRetention.Tool`. Command: `umami-retention`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private
feed. This README does not imply availability on nuget.org.
