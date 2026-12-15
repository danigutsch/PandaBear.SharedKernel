# PandaBear.SharedKernel.Branding.EntityFrameworkCore

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Entity Framework Core persistence for revisioned branding settings, content-addressed logos, the outbox source and the consumer
projection. It targets PostgreSQL.

## Source store

`AddBrandingStore<TContext>(options)` registers `IBrandingSettingsStore`, `IBrandingSettingsRevisionStore` and
`IBrandingSourceRecovery` over `TContext`, and adds the model through `IDbContextConfiguration<TContext>`. The context applies its
configuration parts in `OnModelCreating`, as for the other SharedKernel EF packages, and the host registers the outbox of the context:

```csharp
services.AddBrandingStore<BrandingDbContext>(new BrandingStoreOptions
{
    AllowedFontFamilies = fonts,
    DefaultSettings = defaults,
});
services.AddIntegrationEvents<BrandingDbContext>().WithStorage(...).WithOutbox().WithPostgreSqlTransportProducer("consumer");
```

Every save writes the current row, an immutable revision and the `BrandingSettingsChangedIntegrationEvent` in one transaction. A writer
that lost the race fails with `BrandingRevisionConflictException`, from the concurrency token on `SourceRevision` or the unique rule
`branding.settings-revision`; nothing retries. A logo is inserted once by content address (`ON CONFLICT DO NOTHING`, then `FOR KEY SHARE`),
so two revisions can share it and a collector cannot delete it under a writer. `AddBrandingLogoReclamation<TContext>(options)` adds the
hosted service that deletes old logos nothing references, in bounded batches with `SKIP LOCKED`.
`BootstrapBrandingRevisions<TContext>()` starts the default settings at revision 1 after migrations.

### Schema

The package creates no schema. The application generates migrations from the model and owns the history table. Table, schema and
column names default to `branding.BrandingSettings`, `BrandingSettingsRevisions`, `BrandingLogos` and `BrandingRecoveryAudits`; set
`BrandingStoreOptions.Schema` and the table names to change them. The outbox table and its payload bound belong to the integration-event
packages and the host's migration.

## Consumer projection

`AddBrandingProjectionStore<TContext>(options)` maps `settings`, `inbox_messages`, `recovery` and `recovery_audit` in the schema of
`BrandingProjectionStorageOptions` (default `branding_projection`) and registers `IBrandingProjectionStore`. The host supplies the
unique rule that names a lost race and the save that translates it, because a plain save reports a lost race as a database error.
Register the applier with `AddBrandingProjection()` from `SharedKernel.Branding`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Branding.EntityFrameworkCore`. C# namespace: `SharedKernel.Branding.EntityFrameworkCore`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed.
This README does not imply availability on nuget.org.
