# PandaBear.SharedKernel.EntityFrameworkCore

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Reusable Entity Framework Core composition, registration, and transaction primitives for shared-kernel workflows.

## Usage

Implement `IDbContextConfiguration<TContext>` to compose model configuration and use the package registration extensions in the owning host. `EfCoreCommandTransactionScope` supplies reusable command transaction mechanics. Consumers retain DbContext ownership, database provider configuration, schemas, migrations, and application transaction policy. `ApplyDbContextOptionConfigurations` enables detailed errors and sensitive data logging for every context when the host passes `enableDevelopmentDiagnostics: true`; pass it only in local development.

## Composing read and write configuration

`IDbContextConfiguration<TContext>` declares three phases: `ConfigureConventions`, `ConfigureOptions`, and `ConfigureModel`. Each has a default interface method that does nothing, so a configuration implements only the phases it uses and needs no empty overrides. Default interface methods are available on every target framework of this package.

`ReadDbContextConfiguration<TContext>` and `WriteDbContextConfiguration<TContext>` are small baselines that set only the default query tracking behavior through `UseQueryTrackingBehavior`: `QueryTrackingBehavior.NoTracking` for the read side and `QueryTrackingBehavior.TrackAll`, the EF Core default, for the write side. EF Core documents no-tracking as the right default for read-only results and `AsTracking` or `AsNoTracking` as per-query overrides ([Tracking vs. No-Tracking Queries](https://learn.microsoft.com/en-us/ef/core/querying/tracking)). The baselines set no provider, schema, model, or diagnostics option; the application keeps those in its own configuration.

A context composes baselines and its own configuration by registering them in order, with no base class. `ApplyDbContextOptionConfigurations` applies them in registration order, so the last registration wins when two configurations set the same option:

```csharp
services.AddDbContextConfiguration(new ReadDbContextConfiguration<AppReadDbContext>());
services.AddDbContextConfiguration(new AppReadConfiguration());
services.AddDbContext<AppReadDbContext>(options =>
{
    options.UseNpgsql(connectionString);
    services.ApplyDbContextOptionConfigurations<AppReadDbContext>(options, enableDevelopmentDiagnostics: false);
});
```

A module that needs a SaveChanges hook registers an `IDbContextConfiguration<TContext>` that adds an interceptor with `AddInterceptors` ([Interceptors](https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors)); `AddDomainEventDispatch<TContext>()` in `PandaBear.SharedKernel.Domain.EntityFrameworkCore` works this way.

## Context-keyed defaults

A provider package that registers a service once per context keys it by `typeof(TContext)`. `AddContextKeyedDefault<TService, TContext>(chooseCall)`
records the context and registers a scoped, unkeyed `TService` that resolves the keyed service of the default context: the context chosen with
`ChooseContextKeyedDefault<TService, TContext>()`, or the only registered one. With several contexts and no choice, resolving the unkeyed service
throws an `InvalidOperationException` that names the contexts and `chooseCall`, instead of binding whichever registered first. The idempotency
store and the integration event outbox use it:

```csharp
services.TryAddKeyedScoped<IIdempotencyStore>(typeof(TContext), (provider, _) => provider.GetRequiredService<EfIdempotencyStore<TContext>>());
services.AddContextKeyedDefault<IIdempotencyStore, TContext>("UseDefaultIdempotencyStore<TContext>()");

// UseDefaultIdempotencyStore<TContext>() chooses the default:
services.ChooseContextKeyedDefault<IIdempotencyStore, TContext>();
```

## Design: explicit composition over generated configuration

Three ways to remove per-context configuration boilerplate were compared:

| Approach | Visible in source | AOT and trimming | Startup surface | Cost |
| --- | --- | --- | --- | --- |
| Explicit `IDbContextConfiguration<TContext>` composition | Yes, one registration line per configuration | Typed calls, no reflection | `AddDbContextConfiguration` and `ApplyDbContextOptionConfigurations` | None beyond the registrations |
| Attributes such as `[ReadDbContextConfiguration]` on a partial context with a source generator | No, the behavior lives in generated code | Compatible when written without reflection scanning | One more attribute package and generator contract | A new `SharedKernel.*SourceGenerator` package with snapshot, consumption, and API baselines |
| Analyzer plus code fix that writes the partial | Yes, once written | Compatible | None at runtime | An analyzer, a code fix, and their tests for a few lines of code |

The decision is explicit composition. The boilerplate a generator or code fix would remove is a context's constructor parameter and the loop that calls `ConfigureConventions` and `ConfigureModel`; this repository has nine such contexts, all in test projects, none in `src` or `samples`, and the baselines reduce the per-context wiring to one registration line per side. That is not enough repeated, real boilerplate to justify a generated or scaffolded file, and generated configuration would hide the option a reader needs to see. Revisit the decision when a consuming repository reports repeated partial contexts that the baselines do not cover.

A context whose `IDbContextConfiguration<TContext>` sets the tracking option itself can leave it out and register the matching baseline before the implementation instead; other options and model configuration stay in the implementation.

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version. The code requires the package's target runtime; integration examples assume application-owned host/provider configuration.

```text
dotnet add package PandaBear.SharedKernel.EntityFrameworkCore --version <validated-candidate-version> --source <private-candidate-feed>
```

```csharp
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.EntityFrameworkCore;

public sealed class AppDbContext : DbContext;
public sealed class AppConfiguration : IDbContextConfiguration<AppDbContext>;

public static class Example
{
    public static IServiceCollection Register(IServiceCollection services)
        => services.AddDbContextConfiguration<AppDbContext>(new AppConfiguration());
}
```

## Unique-rule violations

An existence check before an insert cannot stop a concurrent request from winning the race; the key or unique index is the real
guard. Report that loss as an application rule instead of a provider exception, without Application code ever seeing EF Core:

1. Name the rule next to the key or index, in the infrastructure model configuration:
   `builder.HasKey(c => c.Id).HasUniqueRule("customer.id")`, `builder.HasIndex(c => c.Email).HasUniqueRule("customer.email")`.
2. Save through `dbContext.SaveChangesTranslatingUniqueViolations(parser, ct)`. A violation of a tagged key or index throws
   `SharedKernel.BuildingBlocks.UniqueConstraintViolationException` with `Rule` set (the provider exception is the inner exception).
   Violations of untagged keys and indexes and every other failure propagate unchanged.
3. Catch `UniqueConstraintViolationException` in the application handler. For a unique index, return the same validation result as the
   pre-check. For the key of a record whose ID the caller sends, return a conflict: the record already exists, and the caller loads it.

A rule works on primary and alternate keys, and on the keys of owned types, split tables and every inheritance mapping. A rule on the
key of a base type covers its derived types. When one row violates several keys and indexes, the database reports one of them:
PostgreSQL the oldest, normally the primary key, and SQLite a unique index before the key. Treat both rules as a possible repeat when
the table has a unique index besides its key.

The parser (`IConstraintViolationParser`) holds all provider knowledge and is registered by the provider package, for example
`AddSqliteConstraintViolationParser()` from `SharedKernel.EntityFrameworkCore.Sqlite` or `AddNpgsqlConstraintViolationParser()` from
`SharedKernel.EntityFrameworkCore.Npgsql`. A violation is matched to a key or index by constraint name (its database name) or by table
and every column, ignoring case, and by schema when the provider reports one. Another database needs one parser class.

### Concurrency conflicts

`dbContext.SaveChangesTranslatingConflicts(parser, ct)` behaves like `SaveChangesTranslatingUniqueViolations` and additionally
translates `DbUpdateConcurrencyException` (an update or delete whose row changed or disappeared since it was read, or whose
concurrency token no longer matches) into `SharedKernel.BuildingBlocks.ConcurrencyConflictException`. The provider exception is kept as
the inner exception and the message never contains data values. Catch it in the application handler and report a conflict instead of
an unexpected failure. A foreign key to a versioned record is translated too; see [versioned records](#versioned-records).
`SaveChangesTranslatingUniqueViolations` does not translate conflicts.

### Results instead of exceptions

Code that returns a `SharedKernel.Results.Result` and does not run through the mediator's `UniqueViolationBehavior` and
`ConcurrencyConflictBehavior` can save with `dbContext.SaveChangesAsResult(parser, uniqueRuleResult, ct)` and need no try/catch:

- success is `Result.Ok()`;
- a violated tagged key or index returns `uniqueRuleResult(rule)`: typically a conflict for a record that already exists, and the same
  field error as the pre-check for a unique index;
- a stale row returns a `Conflict` result with the code `ResultErrorCodes.ConcurrencyConflict` and
  `DbContextResultExtensions.ConcurrencyConflictMessage`, the same result as the mediator's `ConcurrencyConflictResults.Stale()`.

After a reported violation or conflict the change tracker is cleared, so the context can be used again; every other failure propagates
unchanged.

```csharp
public Task<Result> Save(CancellationToken ct) => db.SaveChangesAsResult(parser, rule => rule switch
{
    "catalog.slug" => Result.Invalid("This slug is already used.", "slug", "This slug is already used."),
    _ => Result.Conflict("A value that must be unique is already in use."),
}, ct);
```

## Versioned records

A record is often more than one row: an order and its lines, a document and its pages. Two people who edit different rows of it still
overwrite each other's decisions. Give the root of the record one version and declare it in the model; every save that changes the root or
one of its parts raises the version by one, and a save that is based on an older version fails.

```csharp
// Model
builder.Entity<Order>().Property(order => order.Version).IsRecordVersion();      // long, also the concurrency token
builder.Entity<OrderLine>().HasOne<Order>().WithMany(order => order.Lines);      // required foreign key: a part

// Context options, after every other interceptor
options.UseNpgsql(connectionString).UseRecordVersions();

// Save: a lost race is a ConcurrencyConflictException
await dbContext.SaveChangesTranslatingConflicts(parser, ct);
```

**Parts.** Owned types, and entities with a required foreign key to the root or to another part, at any depth. An entity with a record
version of its own is a record, not a part of the one that it references. Where this default does not fit, end the relationship with
`RaisesRecordVersion()` for an optional foreign key, or with `RaisesRecordVersion(false)` for an entity that requires the record and is
not part of it:

```csharp
builder.Entity<Attachment>().HasOne<Order>().WithMany().HasForeignKey(attachment => attachment.OrderId).RaisesRecordVersion();
builder.Entity<PrintJob>().HasOne<Order>().WithMany().HasForeignKey(job => job.OrderId).RaisesRecordVersion(false);
```

**The root must be tracked.** A save that changes a part whose root the context does not track throws an `InvalidOperationException` that
names both entities, and stores nothing: without the root there is no version to compare. Load the root with its part.

**One save, one step.** The version grows by one however many parts change, also when a failed save is repeated. A part that
moves to another record raises the version of both. A new record keeps the version that it starts with, and deleting a record compares its
version. The application never assigns the property.

**What the change tracker does not see.** `dbContext.Entry(order).MarkRecordChanged()` counts as a change in the next save, for a part
that the context does not track or a row that belongs to the record only in some cases. `ExecuteUpdate` and `ExecuteDelete` change no
version either: run them in one transaction with a save that marks the record.

**Decisions on a record that the save does not change.** `dbContext.Entry(customer).RequireUnchanged()` makes the save fail when the customer
changed since it was read, and leaves its version as it is. Two saves that only require the same record do not conflict.

**Lost references.** Another save can delete the record that this one references, or reference the record that this one deletes. The
database then reports a foreign key, not a version. `SaveChangesTranslatingConflicts` reports both as `ConcurrencyConflictException` when the
foreign key references a versioned record or a part of one; a foreign key to any other entity propagates unchanged. Check in the
application whether a record is still referenced before you delete it, so that the conflict always means a lost race.

`SaveChangesTranslatingConflicts` throws an `InvalidOperationException` when the model declares a record version and the context options lack
`UseRecordVersions()`. Interceptors run in the order in which they are added, so add one that changes entities, such as the domain event
dispatch, before it.

## Audit entries in the same save

`CurrentSaveChangesDbContext.Current` is the context whose SaveChanges is running on the current async flow; the domain-event dispatch
interceptor of `PandaBear.SharedKernel.Domain.EntityFrameworkCore` sets it while handlers run. `SaveChangesAuditTrailSink<TDbContext, TEntry>`
is the `IAuditTrailSink<TEntry>` of `PandaBear.SharedKernel.AuditTrail` for that case: it adds each entry to the running
`TDbContext` save, so the entry is written in the same transaction as the change it records. An append while no `TDbContext` is saving,
including during another context's save, throws `InvalidOperationException` and stages nothing; a cancelled token throws before anything is
added. The context maps `TEntry` like any other entity.

Register one sink per entry type; a second registration for the same entry type adds nothing and an existing sink is kept:

```csharp
services.AddSaveChangesAuditTrailSink<AppWriteDbContext, OrderAuditRecord>();
services.AddSaveChangesAuditTrailSink<AppWriteDbContext, RefundAuditRecord>();
```

When an entry needs more bookkeeping in the same save, derive a sink, override `OnAppended(dbContext, entry, ct)`, which runs after the
entry was added, and register the derived class as the entry's `IAuditTrailSink<TEntry>` instead.

## JSON list columns

`property.HasJsonConversion()` maps an `IReadOnlyList<T>` of plain values (strings, numbers, ids, small records) to one required JSON
text column, written with `JsonSerializerOptions.Web` (camel case). Lists are compared by their JSON, so assigning an equal list writes
nothing and a change made in place is detected. Use it for lists that are read and written with their owner and never queried.

```csharp
builder.Property(tour => tour.Cities).HasJsonConversion();
```

Entity Framework Core 10's own JSON mapping is the first choice for a new model: primitive collections for lists of plain values, and
`ComplexCollection(...).ToJson()` for lists of reference-type records. Those keep a different stored shape (the CLR property names unless
renamed with `HasJsonPropertyName`, no value-type records) and a different model, so moving an existing value-converted column to them
needs a migration and a data rewrite; `HasJsonConversion` keeps such columns as they are. It uses reflection-based `System.Text.Json`,
so it is marked as not trimming- or Native-AOT-compatible.

## Content revision

`RevisionCache` (`SharedKernel.Caching`) reads a revision number that grows with every content change. This package keeps it on the
writing side. The application owns the row: an entity with a `long` value, in a table that holds exactly one row (seed it with `HasData`
at 0).

```csharp
public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) =>
    this.SaveChangesIncrementingRevision<ContentRevision>(
        row => row.Value,
        ct => base.SaveChangesAsync(acceptAllChangesOnSuccess, ct),
        cancellationToken);

public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
    throw new NotSupportedException("Use SaveChangesAsync so the content revision grows with the change.");
```

- When any entity other than the revision row was added, modified or deleted (changes are detected first), the save and a single
  `UPDATE ... SET Value = Value + 1` run in one transaction: concurrent writers never lose a bump, and a failed save leaves the revision
  alone. Inside the caller's transaction both commit or roll back with it; otherwise the helper opens and commits its own.
- A save without content changes, or one that only changes the revision row, does not increment it.
- `dbContext.IncrementRevision<TRevision>(row => row.Value, ct)` increments it alone, for a change made without tracked entities (for
  example `ExecuteDelete` in the caller's transaction).
- A change made with SQL outside the context does not increment the revision.

It is a save helper called from the override rather than a `SaveChangesInterceptor`, because an interceptor that opens the transaction
in `SavingChanges` cannot guarantee to close it: a failure after `SavingChanges` but before the save starts (for example in another
interceptor) reaches no `SaveChangesFailed`, and the context would keep the transaction open.

## Literal LIKE patterns

`SqlLikePattern.ContainsLiteral(text)` builds a parameter value for a literal SQL `LIKE` or `ILIKE` contains search: it wraps the
text in `%` and escapes each literal `%`, `_` and `\` with a backslash. Pass the pattern and `SqlLikePattern.EscapeCharacter` (`\`)
to the provider, for example `EF.Functions.Like(column, pattern, SqlLikePattern.EscapeCharacter)` or `EF.Functions.ILike(...)` on
PostgreSQL. Apply `SearchKey.Of` of `PandaBear.SharedKernel.InputNormalization` first when your query compares search keys. The
pattern preserves the supplied text and returns `%%` for an empty string; the caller decides how to handle blank input.

## Design-time context factories

`DesignTimeDbContextFactory<TContext>` is an optional base class for the
[design-time factory](https://learn.microsoft.com/ef/core/cli/dbcontext-creation#from-a-design-time-factory) that `dotnet ef` and
migration bundles use to create a context without starting the application. The subclass gives three things: the connection string
name, the provider call and the constructor call.

```csharp
internal sealed class OrdersDbContextFactory : DesignTimeDbContextFactory<OrdersDbContext>
{
    protected override string ConnectionStringName => "orders-db";

    protected override void Configure(DbContextOptionsBuilder<OrdersDbContext> options, string connectionString) =>
        options.UseNpgsql(connectionString);

    protected override OrdersDbContext Create(DbContextOptions<OrdersDbContext> options) => new(options);
}
```

The connection string comes from the environment variable `ConnectionStrings__{name}`, here `ConnectionStrings__orders-db`: the
variable that the .NET configuration system reads as `ConnectionStrings:orders-db` and that an Aspire AppHost sets for a referenced
database, so the tools and the application share one setting. To read it from somewhere else, such as the arguments after `--`,
override `ReadConnectionString(args)` and, for the error message, `ConnectionStringSource`. When the value is missing, empty or
white space, `CreateDbContext` throws an `InvalidOperationException` that names the context and the source, for example
`No connection string is set to create 'OrdersDbContext' at design time. Set it in the environment variable
'ConnectionStrings__orders-db'.` The class never logs the connection string and never puts it in a message. The package needs no
`Microsoft.EntityFrameworkCore.Design` reference for this: `IDesignTimeDbContextFactory<TContext>` is part of
`Microsoft.EntityFrameworkCore`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.EntityFrameworkCore`. C# namespace: `SharedKernel.EntityFrameworkCore`. Assembly/project identity: `SharedKernel.EntityFrameworkCore`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## Applying migrations at start-up

`await app.Services.ApplyMigrations<AppDbContext>();` applies every pending migration of the context in a new service scope and leaves an
up-to-date database unchanged. Call it once at start-up, before the application accepts requests. It returns `true` after migrating, and
`false` without doing anything when the context uses a non-relational provider, such as the in-memory provider of a test host, so a host
can skip its other relational schema work the same way. `EnsureMigrationsApplied` passes for such a context.

When several hosts share one database and only one owns the schema, the others call
`await app.Services.EnsureMigrationsApplied<AppDbContext>();` instead. It reads the applied migrations without writing, so it works on a
read-only connection, and throws `InvalidOperationException` naming the context, the number of pending migrations and the first one while
the owner has not migrated yet. A missing database counts as one without any migration and is not created.
