# PostgreSQL test support

Package ID: `PandaBear.SharedKernel.Npgsql.Testing`. Namespace: `SharedKernel.Npgsql.Testing`.
Packages remain preview and are consumed from a validated local candidate; registry publication is deferred.

`PostgreSqlTestDatabasePool` leases independent databases on a caller-owned PostgreSQL server. It starts
no containers and owns no application migrations. Dispose each lease after its scenario, then dispose the
pool before stopping the server. The pool retries outstanding cleanup without affecting sibling pools.

```csharp
await using var pool = new PostgreSqlTestDatabasePool(serverConnectionString);
await using var database = await pool.Create(cancellationToken);
var connectionString = database.ConnectionString;
// Run the consumer's migrations and scenario using this isolated connection string.
```

When another component starts the server on demand, pass a resolver instead of a connection string. The
pool calls it on the first `Create`, inside its gate and with that caller's token, and keeps the first
successful result. A failed or cancelled resolution registers no database, so the next `Create` resolves
again. A pool that never created a database never calls the resolver: disposing it neither resolves nor
contacts a server. A resolver that returns `null` or a blank string is a defect, not a retry signal: `Create`
fails with `InvalidOperationException` and registers nothing, so a resolver whose server is not ready yet must wait
or throw. Other resolver failures reach the caller of `Create` unchanged. `OnDemandResource<T>` from
`PandaBear.SharedKernel.IntegrationTesting` is a natural source.

```csharp
await using var server = new OnDemandResource<AspireTestApplication>(startServer);
await using var pool = new PostgreSqlTestDatabasePool(async ct =>
    await (await server.Get(ct)).GetConnectionString("postgres", ct));
await using var database = await pool.Create(cancellationToken);
```

The connection must permit database creation. Names are generated internally. Cleanup uses a bounded,
cancellation-independent connection and forced database removal; failures retain ownership for the pool's
final cleanup. The lease owns `DataSource`; additional sources returned by `CreateDataSource` belong to
the caller and should be disposed before the lease. Never use production database credentials here.

## Template databases

A suite whose databases need a schema would apply its migrations to every leased database. Describe the preparation once as a
`PostgreSqlTestDatabaseTemplate`, keep that instance for all tests that share the schema, and pass it to `Create`:

```csharp
private static readonly PostgreSqlTestDatabaseTemplate Migrated = new(async (connectionString, ct) =>
{
    await using var dataSource = NpgsqlDataSource.Create(connectionString);
    await ApplyMigrations(dataSource, ct);
});

await using var database = await pool.Create(Migrated, cancellationToken);
```

The first `Create` for a template creates an empty database, runs the preparation on it, and leases a copy made with
`CREATE DATABASE ... TEMPLATE`; later calls only copy. Each pool prepares one database for each template instance it is given, owns
it like a leased database, and drops it when the pool is disposed. A failed or cancelled preparation drops the database, and the
next `Create` prepares a new one. The preparation runs inside the pool's gate, so other `Create` calls of that pool wait for it.

PostgreSQL copies only a database that no session is connected to. The preparation therefore receives a connection string with
`Pooling=false`, so closing a connection ends its session instead of returning it to a pool; use that string for everything the
preparation opens. After the preparation the pool makes the database refuse new connections (`ALLOW_CONNECTIONS false`) and ends
the sessions still connected to it with `pg_terminate_backend`, so a connection that the preparation left in a pool of its own
does not fail the copy, and nothing can change the template afterwards. Ending those sessions needs the pool's role to be a
superuser or a member of the role that opened them. The copies accept connections and use the pool options of the pool, as every
lease does. A copy takes the template's encoding, locale and contents, not database-level settings or privileges.

[PostgreSQL template databases](https://www.postgresql.org/docs/current/manage-ag-templatedbs.html) ·
[PostgreSQL `CREATE DATABASE`](https://www.postgresql.org/docs/current/sql-createdatabase.html) ·
[PostgreSQL `pg_terminate_backend`](https://www.postgresql.org/docs/current/functions-admin.html#FUNCTIONS-ADMIN-SIGNAL) ·
[Npgsql `Pooling`](https://www.npgsql.org/doc/connection-string-parameters.html#pooling)

## Bounded and named pools

Every leased database gets its own Npgsql pool, by default with up to 100 connections that stay open for 300 seconds of
idleness. Suites that run several test classes at once, or several application stacks on one server, can exhaust the server's
`max_connections` (`53300: sorry, too many clients already`). Pass `PostgreSqlConnectionPoolOptions` to bound and name the
pools of every lease; options that are not set keep the connection string's value, and a pool without options uses the connection string's settings:

```csharp
await using var pool = new PostgreSqlTestDatabasePool(serverConnectionString, new PostgreSqlConnectionPoolOptions
{
    MaximumPoolSize = 5,
    ConnectionIdleLifetime = TimeSpan.FromSeconds(15),
    ConnectionPruningInterval = TimeSpan.FromSeconds(5),
    ApplicationName = "myapp-tests",
});
await using var database = await pool.Create(cancellationToken);
```

The options apply to the lease's `ConnectionString`, its `DataSource`, and every source `CreateDataSource` returns, but not to
the short administrative connections that create and drop databases. Durations are whole seconds, and the idle lifetime must not
be shorter than the pruning interval, which Npgsql refuses; the pool checks both before it leases anything. `ApplicationName`
appears in `pg_stat_activity.application_name`, so a connection count by name shows which suite or stack holds the server.

An application under test gets its own pools from the connection strings it receives. `ApplyTo` derives a bounded one from a
server or lease connection string:

```csharp
var stackPools = new PostgreSqlConnectionPoolOptions
{
    MaximumPoolSize = 3,
    ConnectionIdleLifetime = TimeSpan.FromSeconds(15),
    ConnectionPruningInterval = TimeSpan.FromSeconds(5),
    ApplicationName = $"myapp-stack-{stack}",
};
configuration["ConnectionStrings:orders"] = stackPools.ApplyTo(ordersLease.ConnectionString);
```

Size the pools for the worst case, when every pool is full at once: the tests' concurrent leases times their maximum pool size,
plus, for each running stack, its connection strings times the pools that use each of them (one per data source or `DbContext`
pool, per process) times their maximum pool size, plus one administrative connection while a database is created or dropped.
Keep that sum below the server's `max_connections` minus `superuser_reserved_connections`. Short idle lifetimes return the
connections of finished tests and quiet workers to the server between those peaks. Bound connections this way, through pool
sizes, rather than by capping test threads: a cap on concurrent leases can deadlock tests that take a second lease while they
hold the first.

[Npgsql pooling parameters](https://www.npgsql.org/doc/connection-string-parameters.html#pooling) ·
[PostgreSQL `max_connections`](https://www.postgresql.org/docs/current/runtime-config-connection.html#GUC-MAX-CONNECTIONS)

## Disposable servers without durability

Every lease drops its database with `DROP DATABASE ... WITH (FORCE)`, and PostgreSQL's `dropdb` forces and waits for an
immediate checkpoint (`RequestCheckpoint(CHECKPOINT_IMMEDIATE | CHECKPOINT_FORCE | CHECKPOINT_WAIT)`), which flushes every
dirty buffer of the server to disk. On a durable server those checkpoints can dominate a suite: in one hosted suite they took
70 to 80 percent of active connection time. A test server whose data is thrown away after the run does not need durability:

```csharp
var server = builder.AddPostgres("postgres").WithoutDurability();
```

`WithoutDurability` passes `PostgreSqlDisposableServer.NonDurableArguments` to the server: `-c fsync=off`,
`-c synchronous_commit=off` and `-c full_page_writes=off`. Use the same arguments for a server started any other way. Never use
them for a server whose data must survive: after a crash such a server can lose or corrupt committed data. The fixture's own
container keeps the default durable settings.

[PostgreSQL `dropdb` (REL_18_STABLE)](https://github.com/postgres/postgres/blob/REL_18_STABLE/src/backend/commands/dbcommands.c) ·
[PostgreSQL non-durable settings](https://www.postgresql.org/docs/current/non-durability.html)

## Who owns the server

`PostgreSqlTestServerFixture` is the native xUnit assembly fixture for library test suites. Creating and
initializing it starts nothing, so a test assembly whose selected tests need no database pays for no container.
The first test that needs a database resolves the server, either by borrowing it or by starting one:

- Borrow: when the environment variable `SHAREDKERNEL_TESTING_POSTGRESQL_CONNECTION_STRING` is set, its value is
  the connection string of a server that another process owns. The fixture only creates and drops its own
  isolated databases on it and never stops it. A value that is not a PostgreSQL connection string with a host
  fails the test that needs a database, with a message that names the variable and never repeats its value. A
  server that does not accept a connection fails it too: the first test that needs a database connects once and
  the failure is cached, so a server that accepts connections and never answers costs the assembly one connection
  timeout, 15 seconds unless the connection string says otherwise, not one per test. A set variable never falls
  back to a container of its own, because that would hide a broken owner and start a second server.
- Own: when the variable is not set or is blank, the fixture starts a PostgreSQL container of its own through
  its `CreateBuilder` override on that first demand and stops it when the assembly is done. The start is shared
  by concurrent tests and a failed start is cached, so it fails every test that needs a database instead of
  repeating a long startup timeout.

The `CreateBuilder` override must remain in the executable test assembly with `NoInlining`, because Aspire uses
the call stack to find generated DCP metadata; the fixture calls it only when it starts a server of its own.

Several assemblies can borrow one server. Whoever runs the tests starts a PostgreSQL server, exports its
connection string in the variable for the test processes, and removes the server after the run. This
repository does that in CI for its three database test assemblies with its test-services host, a project that
is not part of the package and that also keeps the shared Umami's database on the same server (see
`tests/README.md` in the repository).

An application that owns its test infrastructure can reuse the building blocks instead of an assembly fixture
of its own: `OnDemandResource<T>` starts the infrastructure on first use and shares it among concurrent tests,
and a `PostgreSqlTestDatabasePool` built with the resolver constructor leases isolated databases from the
server that resource provides, without starting anything until a test creates its first database.

## Why not named persistent containers

Several test processes cannot share one container through `WithContainerName` and
`ContainerLifetime.Persistent` with the defaults of this package. This was checked with Aspire 13.6.1 and DCP
0.26.5, in AppHost projects without user secrets.

- Aspire reuses a persistent container only when its lifecycle key matches, and the key includes the host port
  and the environment, including the generated password. Every test process draws its own random proxyless port
  and password, so a later process stops, removes and recreates the shared container under the earlier one,
  which fails with connection errors 57P01, 57P03 and 28P01.
- DCP never removes a persistent container, so something outside the test processes would have to remove it
  after the run.
- It worked only when an external run owner fixed the name, the port and the password for the whole run. The
  owner host does that without relying on key equality: one process owns the server and the others borrow its
  connection string. Aspire can also keep a generated password and public port of a persistent resource in
  user secrets; that way was not tried.

The package uses the existing Npgsql, Aspire PostgreSQL, Aspire testing and xUnit core dependencies.
Application authentication, browser setup, resource images, reset policy and business assertions remain
consumer-owned. No custom runner or discovery framework is required.

## Logical archive rehearsals

`PostgreSqlTestArchiveClient` exports a logical PostgreSQL archive from a caller-owned lease into a private
`TestWorkspace`. Choose a small archive cap for the synthetic fixture. The client streams the dump to the
file and only buffers the bounded, digest-verified bytes needed by the native listing and restore commands.
Keep the workspace alive through the restore and any artifact comparisons.

Supply pinned `pg_dump` and `pg_restore`, either directly or through your fixture's existing container command.
The command factory receives the tool name and relevant lease, and returns a fresh absolute executable
with any prefix in `ProcessStartInfo.ArgumentList`. Put authentication in the caller's approved environment
mechanism and avoid passwords in arguments. The client supplies the leased database name and required archive
options. A container-based client must accept binary standard input for listing and restoring.

Restore into a distinct, prepared lease. The caller provisions the effective owner, any required roles and
extensions, and database-level privileges. The caller also verifies its data, owners, and grants afterward.
The helper preserves native atomic restore, returns the bounded table of contents, and reports exit codes
without echoing child diagnostics. Do not use production credentials or production backups in a test fixture.

## Catalog snapshots for migration rehearsals

`PostgreSqlCatalogSnapshot` captures the structure of a database so a rollback rehearsal can prove that `Down`
restores what `Up` changed. Capture before applying a migration, apply it and roll it back, capture again, and
compare:

```csharp
var before = await PostgreSqlCatalogSnapshot.Capture(database.DataSource, static name => name is "billing" or "public", ct);
// Apply the migration, then roll it back.
var after = await PostgreSqlCatalogSnapshot.Capture(database.DataSource, static name => name is "billing" or "public", ct);
after.AssertMatches(before);
```

The snapshot reads only `pg_catalog`. It captures schema names; tables; columns with their position among the
live columns, type, collation, nullability, default, identity, and generation expression; primary key, foreign key,
unique, check, and exclusion constraints as `pg_get_constraintdef` writes them; indexes as `pg_get_indexdef` writes
them, including invalid ones; user triggers with their enabled state and function; views; sequences; and functions
and procedures that no extension owns. It captures no roles, owners, privileges, statistics, or rows. Without a
filter it captures every schema except `information_schema` and the `pg_` system schemas; the overload with a
predicate captures only the schemas the predicate accepts.

Two snapshots are equal when they hold the same objects with the same definitions. `DescribeDifferences(expected)`
returns an empty string for equal snapshots, and otherwise one entry per object: `missing` (only in the expected
snapshot), `unexpected` (only in this one), or `changed`, with both definitions. `AssertMatches(expected)` throws
`PostgreSqlCatalogMismatchException` with that report.

Three gotchas made rehearsals pass when they should have failed:

- EF Core 11 scaffolds `migrationBuilder.EnsureSchema(name)` in `Up` but no `DropSchema(name)` in `Down`, so a
  rollback leaves the schema behind. A comparison of tables alone misses it; the snapshot compares schema names, so
  add the `DropSchema` call to `Down` by hand.
- `information_schema` lists only the objects that the current role has a privilege on, so a scoped role sees fewer
  tables there than exist. The snapshot reads `pg_catalog`, which lists every object to every role.
- PostgreSQL 18 also records each NOT NULL constraint in `pg_constraint`, with `contype = 'n'`, which changes exact
  constraint counts between server versions. The snapshot leaves those rows out; each column's nullability already
  records them.

## Pausing inserts and waiting for blocked sessions

`TableInsertLock.Take(dataSource, ["schema.table", ...], ct)` locks the tables in `SHARE ROW EXCLUSIVE` mode in its own
transaction. Reads and other work keep running while every insert, update and delete waits, so a test can hold a writer at a
known point, run a competing operation, then `Commit` to release both. The names are quoted as identifiers on the server; an
empty name or part throws. `WaitForWaiters(count, ct)` waits until that many sessions are blocked behind it, and
`PostgreSqlBlockedSessions.WaitForCount` and `WaitForBlockedBy(processId)` do the same for any lock holder by reading
`pg_stat_activity`. Waits poll every 25 ms and throw `TimeoutException` after 30 seconds unless the caller passes another
budget, and `OperationCanceledException` when the caller cancels.
