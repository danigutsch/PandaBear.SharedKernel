# PandaBear.SharedKernel.Results.AspNet

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Map transport-neutral result statuses to conventional ASP.NET Core HTTP status codes without placing HTTP dependencies in the Results contract package. Use the mappings at an endpoint boundary; the application still owns authorization and any response beyond these mappings. Undefined statuses throw rather than silently selecting a success code.

## Install

Replace both placeholders with an actually validated candidate version and its private feed; the placeholders do not identify a published package version.

```text
dotnet add package PandaBear.SharedKernel.Results.AspNet --version <validated-candidate-version> --source <private-candidate-feed>
```

## Example

```csharp
using SharedKernel.Results;
using SharedKernel.Results.AspNet;

public static class Example
{
    public static int MissingItemStatus() => ResultStatus.NotFound.ToHttpStatusCode();
}
```

## Constraints

Check success/failure before accessing payloads; propagate cancellation in asynchronous flows. Keep business validation in its owning domain. Registry publication remains deferred.

Package ID: `PandaBear.SharedKernel.Results.AspNet`. C# namespace: `SharedKernel.Results.AspNet`. Assembly/project identity: `SharedKernel.Results.AspNet`.

## Minimal API responses

`result.ToHttpResult()` returns 204 for Ok and NoContent and 202 for Accepted. `Result<T>.ToHttpResult()` returns 200 with the value for Ok,
201 with the value for Created, and 202 with the value for Accepted. A Created response sets no `Location` header; set one in the
endpoint when you need it. A failure becomes a validation problem (invalid results, with their field errors) or a problem response
with the mapped status code.

- A failure that maps to HTTP 5xx (Error, CriticalError, Unavailable) never sends the result's own detail to the client, because it may
  hold internal text such as exception messages, SQL or paths. The response carries a fixed detail instead:
  `ResultHttpExtensions.InternalServerErrorDetail` ("An unexpected error occurred.") for 500 and
  `ResultHttpExtensions.ServiceUnavailableDetail` ("The service is temporarily unavailable.") for 503. Log the real detail yourself.
- A failure that maps to 4xx (Invalid, Unauthorized, Forbidden, NotFound, Conflict) sends the result's detail, so keep those details
  safe for callers to read.
- An uninitialized result (`default(Result)` or `default(Result<T>)`) throws `InvalidOperationException` instead of becoming a response.

## Typed minimal API responses

A handler that returns a typed `Results<...>` declares its responses, so OpenAPI documents them without `.Produces` calls.
`ToTypedHttpResult(success)` maps a result to one fixed union whose failures cover every result status:

| Result | Response |
| --- | --- |
| success | the response `success` builds (from the value for `Result<T>`) |
| `Invalid` | `ValidationProblem` (400) with every field message, the result's detail and code |
| `NotFound` | `NotFound<ProblemDetails>` (404) with the result's detail and code |
| `Conflict`, with any code | `Conflict<ProblemDetails>` (409) with the result's detail and code |
| `Unauthorized`, `Forbidden` | `ProblemHttpResult` with the mapped status, the result's detail and code |
| `Error`, `CriticalError`, `Unavailable` | `ProblemHttpResult` with the mapped status and the fixed detail, without a code |

```csharp
private static async Task<Results<Ok<TourDto>, ValidationProblem, NotFound<ProblemDetails>, Conflict<ProblemDetails>, ProblemHttpResult>> Rename(
    Guid id, RenameTourDto body, ISender sender, CancellationToken ct) =>
    (await sender.Send(new RenameTour(id, body.Name), ct)).ToTypedHttpResult(TypedResults.Ok);

private static async Task<Results<NoContent, ValidationProblem, NotFound<ProblemDetails>, Conflict<ProblemDetails>, ProblemHttpResult>> Delete(
    Guid id, ISender sender, CancellationToken ct) =>
    (await sender.Send(new DeleteTour(id), ct)).ToTypedHttpResult(TypedResults.NoContent);
```

The union declares 400, 404 and 409 next to the success response; `ProblemHttpResult` declares nothing, so 401, 403 and 5xx stay
undocumented unless the endpoint adds them. The success callback runs only for a successful result; to reload data after a command,
bind the reload into the result first (`Bind`, `Map`), so a missing record still becomes the 404.

When an endpoint declares another union, such as one with `UnauthorizedHttpResult` for a missing caller identity, build it from the
same typed pieces. Each works on `Result` and `Result<T>` and throws `InvalidOperationException` for a result of another status:

- `result.ToValidationProblem()`: `ValidationProblem` for an `Invalid` result.
- `result.ToNotFound()`: `NotFound<ProblemDetails>` for a `NotFound` result.
- `result.ToConflict()`: `Conflict<ProblemDetails>` for a `Conflict` result.
- `result.ToProblem()`: `ProblemHttpResult` for any failure, an invalid one with its field messages. It declares no response type, so use
  it where the endpoint must not publish a failure, or for 401, 403 and 5xx.

```csharp
private static async Task<Results<Created, UnauthorizedHttpResult, ValidationProblem, NotFound<ProblemDetails>, Conflict<ProblemDetails>, ProblemHttpResult>> Open(
    OpenRequestDto body, ISender sender, HttpContext context, CancellationToken ct)
{
    if (context.User.Identity?.Name is not { } actor)
    {
        return TypedResults.Unauthorized();
    }

    var result = await sender.Send(new OpenRequest(body, actor), ct);
    return result.Status switch
    {
        ResultStatus.Ok => TypedResults.Created($"/api/v1/requests/{body.Id:D}"),
        ResultStatus.Invalid => result.ToValidationProblem(),
        ResultStatus.NotFound => result.ToNotFound(),
        ResultStatus.Conflict => result.ToConflict(),
        _ => result.ToProblem(),
    };
}
```

The bodies are the ones `ToHttpResult()` sends: problem details with the standard title for the status, written as
`application/problem+json`, and the fixed detail for 5xx.

## Error codes

The problem body of a client failure (4xx) carries the result's error code in the member `code`
(`ResultHttpExtensions.ProblemCodeMember`), so a client reacts to a failure without comparing its text. `Result.Conflict(detail,
"already_created")` becomes:

```json
{ "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10", "title": "Conflict", "status": 409, "detail": "The tour already exists.", "code": "already_created" }
```

A .NET client reads it as `HttpOutcome.ProblemCode` of `PandaBear.SharedKernel.HttpClients`. A server-side failure (5xx) carries no code,
because the code of an internal failure is not for callers.

## Optimistic concurrency over HTTP

`ToHttpResult(version)` sets the numeric version of a record as the strong `ETag` of a successful read. The write that is based on it reads
`If-Match` with `IfMatchCondition` of `PandaBear.SharedKernel.HttpCaching.AspNetCore`, which this package references: a request without the
header gets 428, an unusable one 400. The operation reports a version that the caller did not read as a conflict with the code
`ResultErrorCodes.ConcurrencyConflict`. For a conditional write that is a failed precondition, so answer 412 instead of 409.

```csharp
group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
    (await sender.Send(new GetThing(id), ct)).ToHttpResult(thing => thing.Version));
group.MapPut("/{id:guid}", async Task<IResult> (Guid id, ThingBody body, HttpRequest request, ISender sender, CancellationToken ct) =>
{
    if (!IfMatchCondition.TryRead(request, out var ifMatch, out var problem))
    {
        return problem;
    }

    var result = await sender.Send(new UpdateThing(id, body, ifMatch.Matches), ct); // Func<long, bool>
    return result.ErrorDetails is { Code: ResultErrorCodes.ConcurrencyConflict } ? PreconditionProblems.Failed() : result.ToHttpResult();
});
group.MapPost("/", async (ThingBody body, ISender sender, CancellationToken ct) =>
    (await sender.Send(new CreateThing(body), ct)).ToCreatedHttpResult(id => $"/api/v1/things/{id}", id => new { id }));
```

`ToCreatedHttpResult(location, body)` answers 201 with a `Location` header and the body you choose, and the usual problem response for a
failure.

Notes: `ToCreatedHttpResult` sends the location as given, so URL-encode path segments you build into it. `ToHttpResult(version)` wraps the
response, which hides the typed `Ok<T>` metadata; declare `.Produces<T>()` on the endpoint for OpenAPI.
