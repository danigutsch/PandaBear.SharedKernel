# PandaBear.SharedKernel.Domain.SourceGenerator

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Source generator for SharedKernel.Domain model support.

## Usage

Reference this package as a compiler analyzer together with `PandaBear.SharedKernel.Domain`. Annotate partial model types with `GenerateValueObjectAttribute` or `GenerateModelSupportAttribute`; assembly defaults use `GenerateModelSupportDefaultsAttribute`. The generator emits mechanical model support during compilation. Optional JSON and EF Core generation requires the corresponding framework references in the consumer.

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version. The code requires the package's target runtime; integration examples assume application-owned host/provider configuration.

```text
dotnet add package PandaBear.SharedKernel.Domain.SourceGenerator --version <validated-candidate-version> --source <private-candidate-feed>
```

Compiler assets are delivered as analyzers. Reference the matching runtime contracts and keep the generator as a development-only reference (`PrivateAssets="all"`). Use a compiler compatible with the Roslyn version pinned in [Directory.Packages.props](../../../Directory.Packages.props).

```csharp
using SharedKernel.Domain;

[GenerateValueObject(UnderlyingType = typeof(Guid))]
public readonly partial record struct ProductId;
```

## Choosing generated model support

- Opt a top-level, nongeneric partial entity or aggregate class into identity equality when it has a stable `IIdentified<TId>.Id` and uses the same equality rule for its full lifetime. Distinct instances with an unassigned identifier compare unequal. Assign identity before storing the model in a hash-based collection. `SKMDL022` identifies an authored `Equals(object)` or `GetHashCode()` that overlaps generated equality. Set `Identity = false` to keep the authored behavior.
- Use a generated `readonly partial record struct` for a single supported scalar with value equality. The generator provides construction and optional parsing. Use `ValidateValue` for an additional caller-owned invariant and check the behavior of the CLR default value at input boundaries. Accessing `Value` on a default string-backed wrapper throws `InvalidOperationException`.
- Use the explicit `ValueObject` base or an authored equality implementation for multi-field models. Specify how collections compare, including ordering and element equality. Keep aggregate transitions and their validation in the aggregate.
- Opt into generated JSON or EF Core converters only where the consumer uses the corresponding adapter. Verify the serialized scalar representation, validated construction, and materialization against the existing consumer contract before adoption.

Generated identity equality suits entities such as a customer, a booking or a tour whose identifier the application command assigns at creation, so a transaction retry keeps it. Multi-field models such as an address or contact details use explicit equality components and keep their application validation and persisted shape.

## Diagnostics

| ID | Default severity | Purpose |
| --- | --- | --- |
| `SKMDL001` | Error | Identity generation requires a partial class. |
| `SKMDL002` | Error | Identity generation requires `IIdentified<TId>`. |
| `SKMDL003` | Error | Identity generation requires a readable Id property. |
| `SKMDL004` | Error | Identity generation requires matching Id type. |
| `SKMDL005` | Error | Identity generation does not support inherited models. |
| `SKMDL006` | Error | Identity generation does not support nested models. |
| `SKMDL007` | Error | Identity generation requires a stable Id property. |
| `SKMDL008` | Error | Identity generation supports class declarations only. |
| `SKMDL009` | Error | Identity generation does not support generic models. |
| `SKMDL010` | Error | Value-object generation requires an underlying type. |
| `SKMDL011` | Error | Value-object generation supports readonly record structs only. |
| `SKMDL012` | Error | Value-object generation requires a partial declaration. |
| `SKMDL013` | Error | Value-object generation does not support nested types. |
| `SKMDL014` | Error | Value-object generation does not support generic types. |
| `SKMDL015` | Error | Value-object generation requires a supported scalar type. |
| `SKMDL016` | Error | JSON value-object generation requires System.Text.Json. |
| `SKMDL017` | Error | EF Core value-object generation requires Microsoft.EntityFrameworkCore. |
| `SKMDL018` | Error | Value-object template does not support the selected underlying type. |
| `SKMDL019` | Error | Value-object generation does not support explicit constructors. |
| `SKMDL020` | Error | Value-object generation requires generated member names to be unused. |
| `SKMDL021` | Error | Value-object generation requires one attribute configuration per type. |
| `SKMDL022` | Error | Identity generation conflicts with a declared equality member. |

### SKMDL001

Identity generation requires a partial class.

Message: `Identity generation requested for '{0}', but the type is not partial`

### SKMDL002

Identity generation requires `IIdentified<TId>`.

Message: `Identity generation requested for '{0}', but the type does not implement IIdentified<TId>`

### SKMDL003

Identity generation requires a readable Id property.

Message: `Identity generation requested for '{0}', but the type does not expose a readable Id property`

### SKMDL004

Identity generation requires matching Id type.

Message: `Identity generation requested for '{0}', but Id type '{1}' does not match IIdentified<TId> type '{2}'`

### SKMDL005

Identity generation does not support inherited models.

Message: `Identity generation requested for '{0}', but the type inherits from '{1}'`

### SKMDL006

Identity generation does not support nested models.

Message: `Identity generation requested for '{0}', but nested types are not supported`

### SKMDL007

Identity generation requires a stable Id property.

Message: `Identity generation requested for '{0}', but Id must be an instance property with no setter or a private setter/init-only setter`

### SKMDL008

Identity generation supports class declarations only.

Message: `Identity generation requested for '{0}', but only class declarations are supported`

### SKMDL009

Identity generation does not support generic models.

Message: `Identity generation requested for '{0}', but generic types are not supported`

### SKMDL010

Value-object generation requires an underlying type.

Message: `Value-object generation requested for '{0}', but UnderlyingType was not set`

### SKMDL011

Value-object generation supports readonly record structs only.

Message: `Value-object generation requested for '{0}', but only readonly record structs are supported`

### SKMDL012

Value-object generation requires a partial declaration.

Message: `Value-object generation requested for '{0}', but the type is not partial`

### SKMDL013

Value-object generation does not support nested types.

Message: `Value-object generation requested for '{0}', but nested types are not supported`

### SKMDL014

Value-object generation does not support generic types.

Message: `Value-object generation requested for '{0}', but generic types are not supported`

### SKMDL015

Value-object generation requires a supported scalar type.

Message: `Value-object generation requested for '{0}', but underlying type '{1}' is not supported`

### SKMDL016

JSON value-object generation requires System.Text.Json.

Message: `JSON value-object generation requested for '{0}', but System.Text.Json is not referenced`

### SKMDL017

EF Core value-object generation requires Microsoft.EntityFrameworkCore.

Message: `EF Core value-object generation requested for '{0}', but Microsoft.EntityFrameworkCore is not referenced`

### SKMDL018

Value-object template does not support the selected underlying type.

Message: `Value-object generation requested for '{0}', but template '{1}' does not support underlying type '{2}'`

### SKMDL019

Value-object generation does not support explicit constructors.

Message: `Value-object generation requested for '{0}', but explicit constructors can bypass generated validation`

### SKMDL020

Value-object generation requires generated member names to be unused.

Message: `Value-object generation requested for '{0}', but member '{1}' is generated by the value-object generator`

### SKMDL021

Value-object generation requires one attribute configuration per type.

Message: `Value-object generation requested for '{0}' with conflicting attribute configuration`

### SKMDL022

Identity generation conflicts with a declared equality member.

Message: `Type '{0}' already declares '{1}'. Set Identity = false to keep the declared equality implementation.`

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Domain.SourceGenerator`. C# namespace: `SharedKernel.Domain.SourceGenerator`. Assembly/project identity: `SharedKernel.Domain.SourceGenerator`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
