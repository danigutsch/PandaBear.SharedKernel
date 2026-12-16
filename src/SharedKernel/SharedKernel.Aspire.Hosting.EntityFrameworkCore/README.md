# SharedKernel.Aspire.Hosting.EntityFrameworkCore

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Adds the Entity Framework Core migrations of a database to an Aspire AppHost. A local run applies them before the project that
needs the schema starts. Publishing writes them as files, so no application applies migrations or needs rights to change the schema.

It wraps [`Aspire.Hosting.EntityFrameworkCore`](https://aspire.dev/integrations/databases/efcore/migrations/), which upstream
publishes only as a preview.

## Usage

```csharp
var server = builder.AddPostgres("server");
var orders = server.AddDatabase("orders-database");
var billing = server.AddDatabase("billing-database");

builder.AddDotnetProject("initializer", "../Initializer/Initializer.csproj")
    .WithReference(orders)
    .WithEFMigrations("orders-migrations", "../Orders/Orders.csproj", "Orders.OrdersDbContext", orders)
    .WithEFMigrations("billing-migrations", "../Billing/Billing.csproj", "Billing.BillingDbContext", billing);
```

Call `WithEFMigrations` once for each context that owns a schema. The project it is called on:

- is the EF Core startup project, so it references every migrations project and `Microsoft.EntityFrameworkCore.Design`;
- waits until all its migrations are applied.

| Mode | Effect |
| --- | --- |
| Run | Waits for the database, then runs `dotnet ef database update`. |
| `aspire publish` | Applies nothing. Writes the bundle `efmigrations/{name}` and the idempotent script `efmigrations/{name}.sql`. |
| Deployment manifest | Lists neither the migrations nor the tool that builds them. |

Give each context a design-time factory, EF Core's `IDesignTimeDbContextFactory<TContext>`, so that the tools and the bundles never
start the application host:

```csharp
internal sealed class OrdersDbContextFactory : IDesignTimeDbContextFactory<OrdersDbContext>
{
    public OrdersDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<OrdersDbContext>()
            .UseNpgsql(Environment.GetEnvironmentVariable("ConnectionStrings__orders-database"))
            .Options);
}
```

Set every option that changes the model there too. Otherwise the migrations describe another model than the application uses.

## Deploy with the bundle or the script

Both files hold the same migrations and use the same history table, so each release can choose per context. Run one of them, not both.

| | Bundle | Script |
| --- | --- | --- |
| Use it | By default | When somebody must approve or change the SQL first |
| Needs | The .NET runtime on the target, no SDK or source | A database client, such as `psql` |
| Two runs at the same time | EF Core's migration lock makes the second wait | Not protected; run one at a time |
| EF Core seeding (`UseSeeding`) | Runs | Does not run |

The identity that runs either of them needs rights to change the schema. The identity of the application does not.

### Bundle

Pass the connection string in the environment variable that the design-time factory reads, for example
`ConnectionStrings__orders-database`. The `--connection` option works too, but an argument is visible in the process list. A bundle
exits with a nonzero status when a migration fails; correct the cause and run it again.

### Script

By default `psql` continues after an error and exits with 0. Stop at the first error instead:

```sh
psql -X -v ON_ERROR_STOP=1 -f orders-migrations.sql
```

Make a change that every database needs in the migration, with `migrationBuilder.Sql`, so that the bundle, the script and the tests
all contain it. Edit the script itself only for one particular database, because no migration and no test knows about that edit.

See [Applying migrations](https://learn.microsoft.com/en-us/ef/core/managing-schemas/migrations/applying) for the upstream guidance.

## Limits

- A bundle is built for the runtime of the machine that publishes. With `RestorePackagesWithLockFile`, every project in the bundle
  needs that runtime in `RuntimeIdentifiers`, or a locked restore fails.
- `Aspire.Hosting.EntityFrameworkCore` `17.0.1-preview.1.26602.2`, the version this package builds against, gives the startup project
  and the migration tool the same environment callbacks, which can leave the startup project without connection strings.
  `WithEFMigrations` gives the startup project its own.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Aspire.Hosting.EntityFrameworkCore`. Assembly/project identity:
`SharedKernel.Aspire.Hosting.EntityFrameworkCore`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
