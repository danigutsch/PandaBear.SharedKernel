# SharedKernel.Domain.Analyzers

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Analyzer project for SharedKernel domain-model encapsulation conventions.

## Purpose

This Roslyn component reports domain state that callers can change without going through behavior.
Rich domain models keep invariants inside entities and aggregates: state changes through
intent-revealing methods, and collections are exposed as read-only views.

Referencing the package marks a project as a domain-model project. The analyzer then treats every
property in the compilation as domain state and every static class that only creates results as a
domain error catalog. Without further configuration, do not reference it from DTO, read-model,
persistence, API, or test projects.

To reference it from every project, for example in `Directory.Build.props`, make the
`SharedKernelDomainProject` property visible to the compiler and set it in the domain-model projects:

```xml
<ItemGroup>
    <PackageReference Include="PandaBear.SharedKernel.Domain.Analyzers" PrivateAssets="all" />
    <CompilerVisibleProperty Include="SharedKernelDomainProject" />
</ItemGroup>
```

```xml
<PropertyGroup>
    <SharedKernelDomainProject>true</SharedKernelDomainProject>
</PropertyGroup>
```

A project that does not set it to `true` is checked only inside its domain types: a type that
implements `IEntity<TId>` or `IAggregateRoot`, derives from `ValueObject`, or is nested in such a
type. `SKDOM001`, `SKDOM002` and `SKDOM003` apply there. `SKDOM004` applies to domain-model projects
only, because a static class carries no sign that its results are domain errors.

## Diagnostics

| ID | Default severity | Purpose |
| --- | --- | --- |
| `SKDOM001` | Warning | Properties should not expose a non-private, non-`init` setter. |
| `SKDOM002` | Warning | Properties visible outside the assembly should not expose mutable collection types. |
| `SKDOM003` | Warning | Domain code should not read the ambient clock (`DateTime.Now`, `UtcNow`, `Today`, `DateTimeOffset.Now`, `UtcNow`, `Guid.CreateVersion7()`). |
| `SKDOM004` | Warning | Top-level static classes whose public methods all return `Result` or `Result<T>` should end with `Errors`. |

## Configuration

Use `.editorconfig` to tune analyzer behavior:

```ini
dotnet_diagnostic.SKDOM001.severity = warning
dotnet_diagnostic.SKDOM002.severity = warning
dotnet_diagnostic.SKDOM003.severity = warning
dotnet_diagnostic.SKDOM004.severity = warning
```

## SKDOM001

Reports a property whose setter is `public`, `internal`, `protected`, `protected internal`, or
`private protected`, including setters required by a domain interface or an explicit interface
implementation. The diagnostic points at the `set` accessor.

```csharp
public sealed class Tour
{
    public string Name { get; set; } // SKDOM001
}
```

Not reported: `private set`, `init`, `private init`, get-only and expression-bodied properties,
positional record properties, overrides (the base declaration reports), and generated code.

Fix: change state through a method that validates the change, and make the setter private.
`SharedKernel.Domain.CodeFixes` offers "Make setter private" when nothing outside the declaring type
writes the property.

## SKDOM002

Reports a property visible outside the assembly whose type is, or implements, `ICollection<T>` or
`ICollection`, such as `IList<T>`, `ICollection<T>`, `ISet<T>`, `HashSet<T>`, `Collection<T>`, or
`Dictionary<TKey, TValue>`.

```csharp
public sealed class Tour
{
    public IList<string> IncludedServices { get; } = new List<string>(); // SKDOM002
}
```

Not reported: `IReadOnlyCollection<T>`, `IReadOnlyList<T>`, `IReadOnlyDictionary<TKey, TValue>`,
`IEnumerable<T>`, `ReadOnlyCollection<T>` and types derived from it, `ReadOnlyDictionary<TKey, TValue>`,
`ReadOnlySet<T>`, `System.Collections.Immutable` and `System.Collections.Frozen` types, internal or
private members, overrides, type parameters, and generated code. Arrays and `List<T>` are left to
CA1819 and CA1002, and visible fields to CA1051, so enable those SDK rules alongside this package.

Fix: keep a private collection, expose `IReadOnlyCollection<T>` or `IReadOnlyList<T>` (for example
`items.AsReadOnly()`), and add intent-revealing methods for each change. There is no automatic fix
because changing the exposed type changes callers.

## SKDOM003

Reports reads of `System.DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `System.DateTimeOffset.Now`,
and `DateTimeOffset.UtcNow`, however they are spelled (`DateTime.UtcNow`, `System.DateTime.UtcNow`, or
`UtcNow` through `using static System.DateTime`), in any member of the compilation. The diagnostic
points at the whole member access. A call of `Guid.CreateVersion7()` without a timestamp is reported too,
because it stamps the identifier with the same clock.

```csharp
public sealed class Tour
{
    public bool HasStarted(DateTime start) => start <= DateTime.UtcNow; // SKDOM003

    public Guid Id { get; } = Guid.CreateVersion7(); // SKDOM003
}
```

Not reported: `DateTime.MinValue`/`MaxValue`, `DateTimeKind`, `Stopwatch`, `TimeProvider.GetUtcNow()`,
parameters such as `DateTime today`, same-named members on your own types, accesses inside `nameof`,
`Guid.CreateVersion7(DateTimeOffset)`, and `Guid.NewGuid()`.

Fix: receive the date or time as an argument (for example `Customer.Create(..., today)`) or use an
injected `TimeProvider`; create a time-ordered identifier with
`Guid.CreateVersion7(timeProvider.GetUtcNow())` or from a time the caller passes. There is no attribute opt-out; use `#pragma warning disable SKDOM003` or an
`.editorconfig` severity. Method groups or other indirect clock reads (for example `DateTime.Now.Date`
is reported once at `DateTime.Now`) are the only forms detected; `TimeZoneInfo.Local` is not.

## SKDOM004

Reports a top-level static class whose public methods all return `SharedKernel.Results.Result` or
`Result<T>` and whose name does not end with `Errors`. Such a class is a catalog of the failures a
domain type can produce; the suffix makes each catalog easy to find beside its type. The diagnostic
points at the class name.

```csharp
public static class OrderFailures // SKDOM004: rename to OrderErrors
{
    public static Result NotFound(Guid id) => Result.NotFound($"Order {id} was not found.");

    public static Result<Order> AlreadyShipped() => Result.Conflict<Order>("The order has already shipped.");
}
```

Only public ordinary methods decide: properties, fields, constructors, and `internal` or `private`
methods are ignored. Not reported: a class with no public method; a class with a public method that
returns anything else, including `Task<Result>` and `Result[]`; a class that declares a public
extension method or only extension blocks, which is a helper and not a catalog; nested, non-static,
and generated classes; and compilations that do not reference `SharedKernel.Results`.

Fix: rename the class. `SharedKernel.Domain.CodeFixes` offers "Rename to '...'", which appends
`Errors` (`OrderError` becomes `OrderErrors`) and updates every reference in the solution. There is
no configuration option. The rule checks only projects that set `SharedKernelDomainProject` to `true`.

## Package boundary

This package owns domain-model encapsulation and naming diagnostics. Keep repository-wide style rules in
`SharedKernel.Style.Analyzers`, test-only rules in `SharedKernel.Testing.Analyzers`, and model
support generation in `SharedKernel.Domain.SourceGenerator`.

## See Also

- [SharedKernel.Domain.CodeFixes](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Domain.CodeFixes/README.md)
- [SharedKernel.Domain](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Domain/README.md)

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Domain.Analyzers`. C# namespace: `SharedKernel.Domain.Analyzers`. Assembly/project identity: `SharedKernel.Domain.Analyzers`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
