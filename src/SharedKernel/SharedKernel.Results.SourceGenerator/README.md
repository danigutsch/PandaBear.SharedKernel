# SharedKernel.Results.SourceGenerator

Incremental source generator for centralized `SharedKernel.Results` error catalogs. It has no standalone package: it ships inside `PandaBear.SharedKernel.Results` as `analyzers/dotnet/cs/SharedKernel.Results.SourceGenerator.dll`, so a consumer references that package alone and receives the generator automatically.

When packing the runtime for .NET 10, the generator targets Roslyn 5.9 so the pinned .NET 10.0.404 Machines compiler can load it. The repository's default package uses its ordinary compiler version.

## Behavior

The generator discovers static result-returning error factories and properties and emits a typed error catalog provider that implements `IResultErrorCatalogProvider`; `ResultErrorCatalog.Read` reads it without member-name reflection. The consumer owns stable identifiers and business error ownership; the generator supplies catalog binding rather than business validation rules. It reports no diagnostics, so it has no diagnostic ID prefix.

## Example

```csharp
using SharedKernel.Results;

public static class ItemErrors
{
    public static Result Missing() => Result.NotFound("Item was not found.");
}
```

C# namespace: `SharedKernel.Results.SourceGenerator`. Assembly and project identity: `SharedKernel.Results.SourceGenerator`.
