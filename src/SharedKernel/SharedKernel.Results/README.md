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

`Result` and `Result<T>` implement `IResultLike<TSelf>`, which adds static factories (`FromError`, `Invalid`, `NotFound`,
`Unauthorized`, `Forbidden`, `Conflict`, `Error`, `CriticalError`, `Unavailable`) to the non-generic `IResultLike` outcome (`Status`,
`IsSuccess`, `IsFailure`, `ErrorDetails`/`TryGetError`). Constrain generic code with `where TResponse : struct, IResultLike<TResponse>`
(no boxing) so an open-generic behavior can short-circuit with `TResponse.Invalid("Validation failed", "name", "Name is required")` for
both shapes. Code that only observes a response of any type, such as the mediator activity behavior, tests `response is IResultLike`.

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

## Field-rule failures

`InvalidField` creates the invalid result of a common field rule with one stable message, so an error factory names the rule and the
field instead of writing the sentence. Each result has status `Invalid`, code `invalid`, the message on `field`, and the message as
its detail. The message starts with `label`, or with `field` when no label is given; pass a label when the key is not what a reader
should see. Messages are invariant English and never contain the rejected input.

| Factory | Message |
| --- | --- |
| `Required(field, label?)` | `{label} is required.` |
| `TooLong(field, maxLength, label?)` | `{label} cannot exceed {maxLength} characters.` |
| `TooShort(field, minLength, label?)` | `{label} must be at least {minLength} characters.` |
| `NotDefined(field, label?)` | `{label} must be a defined selection.` (an undefined enum value or other closed-set choice) |
| `OutOfRange(field, minimum, maximum, label?)` | `{label} must be between {minimum} and {maximum}.` (inclusive bounds, invariant culture; put a unit in the label) |

Keep the factories in the domain's `*Errors` class and return the call directly, so the error catalog documents them:

```csharp
public static class CustomerErrors
{
    public static Result EmptyBirthDate() => InvalidField.Required("BirthDate", "Birth date");

    public static Result NotesTooLong(int maxLength) => InvalidField.TooLong("notes", maxLength, "Notes");

    public static Result InvalidBikeType() => InvalidField.NotDefined("BikeType");
}
```

The code stays `invalid` for every rule: `ValidationErrors` merges several field failures into one `invalid` result, so a rule-specific
code would not survive. The catalog identifier of the factory (such as
`customererrors-emptybirthdate`) and the message identify the rule. A rule these factories do not cover, such as a cross-field check,
uses `Result.Invalid(detail, field, message)` or `ValidationErrors.Add(field, message)`.

## Error codes

`ResultErrorCodes` holds the stable codes. A `ResultError` carries its failure `Status` next to its `Code`, and `Result.FromError`,
`Ensure` and `ConvertError` keep both. `new ResultError(detail, code)` derives the status from the code; a code that is not in
`ResultErrorCodes` is an `Error`.

A conflict can carry a code of the application, so a caller can tell it from any other conflict. The status stays `Conflict`, and the
code of another status, such as `not_found`, is rejected:

```csharp
Result.Conflict("The tour already exists.", "slug_taken");
```

`ResultErrorCodes.ConcurrencyConflict` (`concurrency_conflict`) marks a record that changed or disappeared since the caller read it: its
status is `Conflict`, like `ResultErrorCodes.Conflict`, so status-based mappings (409, a form's conflict message) treat both alike, and a
caller that must recognize a stale version compares `ErrorDetails.Code` instead of the message.

`CreationResults.AlreadyCreated()` and `AlreadyCreated<T>()` are the error of a create whose identifier the caller chose: the identifier
already names a record, so the request is a repeat. They return a `Conflict` with the code `ResultErrorCodes.AlreadyCreated`
(`already_created`) and a fixed detail that names no record, so a client can tell a repeat from any other conflict and load the
record instead. `SharedKernel.HttpClients` reads the code from the problem body.

## Reading error catalogs

The bundled generator emits one provider per assembly that has static `*Errors` classes whose members return a `Result` factory call
(`Result.Invalid`, `Result.NotFound` and the other failure factories) or an `InvalidField` call, whose message becomes the detail
template. A template shows the value of a literal or a named constant and names everything else (`{maxLength}`). An entry lists the constant code that
`Result.Conflict(detail, code)` passes, or names the argument (`{code}`). It names the provider in
`[assembly: ResultErrorCatalogProvider(typeof(...))]` and implements `IResultErrorCatalogProvider` on it.
`ResultErrorCatalog.Read(assemblies)` reads the providers of the given assemblies through that interface, not by
member name, and returns their entries ordered by `Identifier` (ordinal). An assembly without a provider adds no
entries. A duplicate identifier, or a declared provider type that does not implement the interface, throws
`InvalidOperationException`. The reader creates each provider through its public parameterless constructor, which the
attribute's trimming annotation preserves. Turning the entries into DTOs, endpoints, or HTTP responses stays with the
application.
