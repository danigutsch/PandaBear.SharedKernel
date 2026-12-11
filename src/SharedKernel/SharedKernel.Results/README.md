# PandaBear.SharedKernel.Results

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Transport-neutral result and option primitives make expected success/failure paths explicit. Use `Result` or `Result<T>` for operations, `Option<T>` for optional values, and the composition extensions for synchronous, task, and value-task flows. `ResultError`, `ResultStatus`, validation errors, and stable error codes carry failure details. The package bundles its error-catalog generator, which has no standalone package.

## Install

Replace both placeholders with an actually validated candidate version and its private feed; the placeholders do not identify a published package version.

```text
dotnet add package PandaBear.SharedKernel.Results --version <validated-candidate-version> --source <private-candidate-feed>
```

## Example

```csharp
using SharedKernel.Results;

public static class Example
{
    public static Result<int> ParseCount(string text)
        => int.TryParse(text, out var value) && value >= 0
            ? Result.Ok(value)
            : Result.Invalid<int>("Count is invalid.", "count", "Use a non-negative integer.");
}
```

## Generic code over `Result` and `Result<T>`

`Result` and `Result<T>` implement `IResultLike<TSelf>`: status, `IsFailure`, `ErrorDetails`/`TryGetError`, plus static factories
(`FromError`, `Invalid`, `NotFound`, `Unauthorized`, `Forbidden`, `Conflict`, `Error`, `CriticalError`, `Unavailable`). Constrain generic code with
`where TResponse : struct, IResultLike<TResponse>` (no boxing) so an open-generic behavior can short-circuit with
`TResponse.Invalid("Validation failed", "name", "Name is required")` for both shapes.

`default(Result)` and `default(Result<T>)` were never produced by an operation, so they are invalid: `Status` is `Unknown`, `IsSuccess` and
`IsFailure` are both false, and `Match` throws `InvalidOperationException`. In generic code test `IsSuccess` for the success path and treat
every other state as not successful; `!IsFailure` does not mean success (for example, commit a transaction only when `IsSuccess` is true).
`Result` and `Result<T>` are the intended implementers of the interface.

## Constraints

Check success/failure before accessing payloads; propagate cancellation in asynchronous flows. Keep business validation in its owning domain. Registry publication remains deferred.

Package ID: `PandaBear.SharedKernel.Results`. C# namespace: `SharedKernel.Results`. Assembly/project identity: `SharedKernel.Results`.

## Reading validation errors

`result.ValidationErrors()` returns the field messages of a result (empty when there are none), and `Result<T>.WithoutValue()` drops
the value while keeping success or the failure.

`ValidationErrors.AddIfFailed(result)` collects the failure of one validation step and ignores a success, so a `Validate` method can
run every step, then return `errors.HasErrors ? errors.ToResult<TData>() : Result.Ok(data)`. A failure that is not `Invalid` throws
`InvalidOperationException`, like `Add`.

`ValidationErrors.Add(field, message)` records one message on a field (the message is also the detail), for a rule that has no
result of its own, such as a cross-field check; a null or blank field or message throws.

## Error codes

`ResultErrorCodes` holds the stable codes; `Result.FromError` derives the status from the code, and an unknown code is an `Error`.
`ResultErrorCodes.ConcurrencyConflict` (`concurrency_conflict`) marks a record that changed or disappeared since the caller read it: its
status is `Conflict`, like `ResultErrorCodes.Conflict`, so status-based mappings (409, a form's conflict message) treat both alike, and a
caller that must recognize a stale version compares `ErrorDetails.Code` instead of the message. `ConvertError` keeps the status and the
whole error, including a custom code.

## Reading error catalogs

The bundled generator emits one provider per assembly that has static `*Errors` classes, names it in
`[assembly: ResultErrorCatalogProvider(typeof(...))]`, and implements `IResultErrorCatalogProvider` on it.
`ResultErrorCatalog.Read(assemblies)` reads the providers of the given assemblies through that interface, not by
member name, and returns their entries ordered by `Identifier` (ordinal). An assembly without a provider adds no
entries. A duplicate identifier, or a declared provider type that does not implement the interface, throws
`InvalidOperationException`. The reader creates each provider through its public parameterless constructor, which the
attribute's trimming annotation preserves. Turning the entries into DTOs, endpoints, or HTTP responses stays with the
application.
