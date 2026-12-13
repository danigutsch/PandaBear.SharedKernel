# PandaBear.SharedKernel.EntityFrameworkCore.Npgsql

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

PostgreSQL support for the shared-kernel Entity Framework Core primitives. It currently provides the PostgreSQL
`IConstraintViolationParser`, which lets `DbContext.SaveChangesTranslatingUniqueViolations` (and `SaveChangesTranslatingConflicts`) report a
key or unique-index violation by application rule, and `SaveChangesTranslatingConflicts` report a lost reference to a versioned record as a
concurrency conflict. The provider-neutral pieces (`HasUniqueRule`, `IsRecordVersion` and the exceptions) are documented with
[SharedKernel.EntityFrameworkCore](../SharedKernel.EntityFrameworkCore/README.md).

The parser recognizes a `PostgresException` anywhere in the inner-exception chain of the `DbUpdateException`:

| SQLSTATE | `PostgresErrorCodes` | Kind |
| --- | --- | --- |
| `23505` | `UniqueViolation` | `ConstraintViolationKind.Unique`: a key or a unique index |
| `23503` | `ForeignKeyViolation` | `ConstraintViolationKind.ForeignKey` |
| `23001` | `RestrictViolation` | `ConstraintViolationKind.ForeignKey`, from `ON DELETE RESTRICT` |

PostgreSQL reports the violated constraint, which for a unique index is the index name, with its table and schema; the rule or the
referenced record is found by these names. The columns are only in the error detail, which Npgsql hides unless `Include Error Detail` is
set, so they are not read. Other errors, such as not-null or exclusion violations, are not reported.

```csharp
services.AddNpgsqlConstraintViolationParser();   // registers IConstraintViolationParser
```

The package references `Npgsql` only, not the EF Core PostgreSQL provider, so it fits any provider version that uses that Npgsql.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.EntityFrameworkCore.Npgsql`. C# namespace: `SharedKernel.EntityFrameworkCore.Npgsql`.
Assembly/project identity: `SharedKernel.EntityFrameworkCore.Npgsql`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
