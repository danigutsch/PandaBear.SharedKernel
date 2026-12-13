# SharedKernel.Results.SourceGenerator

Incremental source generator for centralized `SharedKernel.Results` error catalogs. It has no standalone package: it ships inside `PandaBear.SharedKernel.Results` as `analyzers/dotnet/cs/SharedKernel.Results.SourceGenerator.dll`, so a consumer references that package alone and receives the generator automatically.

When packing the runtime for .NET 10, the generator targets Roslyn 5.9 so the pinned .NET 10.0.404 Machines compiler can load it. The repository's default package uses its ordinary compiler version.

## Behavior

The generator discovers static result-returning error factories and properties whose body is one `Result` failure factory call or one `InvalidField` call, and emits a typed error catalog provider that implements `IResultErrorCatalogProvider`; `ResultErrorCatalog.Read` reads it without member-name reflection. The consumer owns stable identifiers and business error ownership; the generator supplies catalog binding rather than business validation rules. It reports no diagnostics, so it has no diagnostic ID prefix.

## Example

```csharp
using SharedKernel.Results;

public static class ItemErrors
{
    public static Result Missing() => Result.NotFound("Item was not found.");

    public static Result NameTooLong() => InvalidField.TooLong("name", 128, "Name");
}
```

For `InvalidField` calls the detail template is the factory's message with constant arguments filled in, such as `Name cannot exceed 128 characters.`, and other arguments shown by name, such as `{maxLength}`; the label falls back to the field as it does at run time.

Every detail template shows the value of a literal or a named constant, with the format of its interpolation in the invariant culture. An enum member and any run-time value are shown by name, such as `{TourState.Open}`.

C# namespace: `SharedKernel.Results.SourceGenerator`. Assembly and project identity: `SharedKernel.Results.SourceGenerator`.
