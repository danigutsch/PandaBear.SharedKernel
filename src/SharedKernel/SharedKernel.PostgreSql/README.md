# PandaBear.SharedKernel.PostgreSql

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Provider-free PostgreSQL rules. The package has no dependency, so a provider-agnostic Entity Framework Core package and a raw Npgsql
package can both use the same rule without taking the other's dependencies. It holds rules that run without a connection or a provider,
such as naming, quoting, limits and storable text; code that talks to the server belongs in `SharedKernel.Npgsql` or the Entity Framework Core
packages.

## Unquoted identifiers

`PostgreSqlIdentifier.IsUnquoted` checks a name that a library writes into SQL text, such as a configured schema or table name:
an ASCII letter or `_`, then ASCII letters, digits, or `_`, at most 63 bytes. PostgreSQL silently truncates a longer name to
NAMEDATALEN-1 (63) bytes, so two long names could select the same object. Only ASCII is accepted, so the character count is the
byte count. The value is not lowercased; PostgreSQL folds an unquoted name to lower case. The idempotency, integration event, and
disposition hold storage options and the event-sourcing schema use it.

## Storable text

PostgreSQL [cannot store the NUL character](https://www.postgresql.org/docs/current/datatype-character.html) (U+0000) in `text`,
`varchar`, `char` or a `jsonb` string, and a UTF-16 surrogate without its partner has no UTF-8 encoding, so a .NET string that
holds either one fails when it is saved. Text that a tool, a model or another process wrote can hold both.
`PostgreSqlText.ToStorable(value)` makes exactly two changes:

- every NUL (U+0000) is removed;
- every lone surrogate is replaced with U+FFFD, the replacement character: a high surrogate (U+D800 to U+DBFF) that no low
  surrogate directly follows, or a low surrogate (U+DC00 to U+DFFF) that no high surrogate directly precedes.

Everything else is kept, including valid surrogate pairs, other control characters and noncharacters, which PostgreSQL stores.
Pairs are read before NUL is removed, so a high and a low surrogate with a NUL between them are both replaced. `null` gives `null`.
When nothing changes, the same string instance is returned and nothing is allocated; otherwise one string is allocated.

`PostgreSqlText.IsStorable(span)` reports whether a text needs no change. `PostgreSqlText.TryWriteStorable(source, destination,
out charsWritten)` writes the cleaned text to a buffer without allocating. The result is never longer than the source, so a
destination of the source's length always fits, and the destination may be the source buffer itself. The function does not
shorten text to a column's length and does not remove secrets.

```csharp
var storable = PostgreSqlText.ToStorable(toolOutput);
```

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version.

```text
dotnet add package PandaBear.SharedKernel.PostgreSql --version <validated-candidate-version> --source <private-candidate-feed>
```

```csharp
using SharedKernel.PostgreSql;

public static class Example
{
    public static string RequireSchema(string schema)
        => PostgreSqlIdentifier.IsUnquoted(schema)
            ? schema
            : throw new ArgumentException("The schema must be an unquoted PostgreSQL identifier.", nameof(schema));
}
```

## Package identity and availability

Package ID: `PandaBear.SharedKernel.PostgreSql`. C# namespace: `SharedKernel.PostgreSql`. Assembly/project identity: `SharedKernel.PostgreSql`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
