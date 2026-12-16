# SharedKernel.Testing.Http

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Reusable HTTP response and message-handler helpers for SharedKernel test suites.

## Usage

Construct `HttpClient` with `TestHttpMessageHandler`, enqueue HTTP or JSON responses, and inspect its captured requests. `HttpResponseFactory.Json` creates explicit test responses. This test handler avoids network access; consumers retain response-disposal and contract assertions.

## Handlers and content

`DelegateHttpMessageHandler` answers every request with a synchronous or asynchronous delegate and passes the caller's cancellation token to asynchronous delegates.
`TrackingStreamContent` copies a source stream, counts serializations and disposes the source with the content.

`TestHttpMessageHandler` hands out queued responses, so it suits tests that know their request count. When the count is
unknown, or requests run concurrently, use one of these thread-safe handlers. Each records every request as a
`CapturedHttpRequest` whose body is buffered on arrival, so `Body` and the headers stay readable after the caller disposes
the request. Each creates a new response per request and leaves its disposal to the caller. `WaitForRequests(count,
cancellationToken)` completes with the first `count` requests once they have arrived.

| Handler | Answers |
| --- | --- |
| `RecordingHttpMessageHandler` | HTTP 200, a fixed status, or a `Func<CapturedHttpRequest, HttpResponseMessage>` |
| `RoutingHttpMessageHandler` | `Map`/`MapJson` routes keyed by method and exact, case-sensitive path (query ignored; mapping a pair again replaces it); HTTP 404 or a fallback delegate otherwise |
| `GatedHttpMessageHandler` | holds each request until `Release()`, then forwards it to an inner handler (HTTP 200 by default) |

```csharp
using var backend = new RoutingHttpMessageHandler();
backend.MapJson(HttpMethod.Get, "/api/items", "[]");
using var gate = new GatedHttpMessageHandler(backend);
using var client = new HttpClient(gate, disposeHandler: false) { BaseAddress = new Uri("https://api.test") };

var send = client.GetAsync(new Uri("/api/items", UriKind.Relative), cancellationToken);
var arrived = await gate.WaitForRequests(1, cancellationToken);   // recorded, still held
gate.Release();
using var response = await send;
```

`GatedHttpMessageHandler` records a request before holding it, and reports held requests in `PendingCount`. A held request
whose token is cancelled throws `OperationCanceledException` without reaching the inner handler (`Cancelled` completes when that
happens, so a test can wait for the cancellation to arrive); disposing the gate fails
held requests with `ObjectDisposedException` and disposes the inner handler. An exception thrown by a response delegate
reaches the caller, and the request stays recorded. Bodies are recorded as strings, so assert binary uploads elsewhere.

Narrow what is held with `Match`, a predicate over the request: other requests pass straight to the inner handler and are
not recorded. `OnlyFirstMatch` holds one request and lets later ones through. `Stage = GatedHttpStage.AfterResponse`
lets the inner handler answer first and holds the response until `Release()`, which is how a test delays only the reply
of a call that already took effect; a response held that way is disposed when the request is cancelled or fails.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Testing.Http`. C# namespace: `SharedKernel.Testing.Http`. Assembly/project identity: `SharedKernel.Testing.Http`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## Problem responses

```csharp
using SharedKernel.Testing.Http;

var problem = await response.ShouldBeValidationProblem(
    expectedDetail: "invalid id",
    expectedCode: "invalid",
    cancellationToken: cancellationToken);
problem.ShouldHaveValidationError("Id", "Id is required.");
problem.ShouldHaveValidationErrors(new Dictionary<string, string[]>
{
    ["Id"] = ["Id is required."]
});
```

`ShouldBeValidationProblem` checks HTTP 400, `application/problem+json`, body status, and a
nonempty errors object containing nonempty message arrays. Detail and top-level `code` are checked
only when supplied. A missing expected code fails; the helper never substitutes a detail for a code.
`ShouldHaveValidationError` allows other fields; `ShouldHaveValidationErrors` rejects extra fields.
Field names and messages are case-sensitive, and message order and multiplicity must match.

For other statuses, use `await response.ShouldBeProblem(HttpStatusCode.NotFound,
expectedCode: "not_found", cancellationToken: cancellationToken)`. Helpers return detached
`JsonElement` values, avoid reflection-based serialization, and leave response ownership with
the caller. Title, type, instance, privacy headers, and application-specific extensions remain
available for explicit assertions.

Each assertion also has an overload that takes `userMessage`, the reason the test expects it to
hold. The `ShouldBeProblem` and `ShouldBeValidationProblem` message overloads take `expectedDetail`
and `expectedCode` explicitly (pass `null` to leave one unchecked), then `userMessage`, then the
optional token:

```csharp
await response.ShouldBeProblem(HttpStatusCode.NotFound, null, "not_found",
    userMessage: "Deleted orders stay deleted.", cancellationToken: cancellationToken);
```

A message overload reports a failure as an `XunitException` whose message starts with
`userMessage` and whose inner exception is the original failure. Argument errors and cancellation
pass through unchanged.

## Hypermedia links

Assert the `links` array of a parsed payload with `JsonElement` helpers:

```csharp
var link = payload.ShouldHaveLink("self");   // object payload; returns the matching link
collection.ShouldAllHaveLink("self");        // nonempty array payload; every item needs the relation
```

`ShouldHaveLink` requires a `links` array containing an object whose `rel` equals the relation
(case-sensitive) and whose `href` is a nonblank string. `ShouldAllHaveLink` fails on an empty array.
Route values and other relations stay in the consuming test. Both have `userMessage` overloads.

## Asserting success responses

```csharp
using SharedKernel.Testing.Http;

var tour = await response.ShouldBeCreated<TourDto>(cancellationToken);   // 201, Location, application/json
response.ShouldHaveLocation("/api/tours/");                              // path prefix of the Location header
response.ShouldHaveETag("\"3\"").ShouldBeNoStore();                      // strong tag; no-store headers
response.ShouldNotHaveHeader("Strict-Transport-Security");               // absent from the response and its content

var dto = await getResponse.ShouldBeOk<TourDto>(cancellationToken);      // 200, application/json, body as TourDto
await deleteResponse.ShouldBeNoContent(cancellationToken);               // 204 with an empty body
var bytes = await exportResponse.ShouldBeFile("text/csv", "tours.csv", cancellationToken);
```

| Assertion | Checks | Returns |
| --- | --- | --- |
| `ShouldHaveStatus(status)`, `ShouldBeOk()`, `ShouldBeAccepted()` | The status code (200, 202) | the response |
| `ShouldBeOk<T>()` | 200, media type `application/json`, a body that deserializes to `T` | `T` |
| `ShouldBeCreated()`, `ShouldBeCreated<T>()` | 201, a `Location` header, and for `T` the same body checks as `ShouldBeOk<T>` | the response, or `T` |
| `ShouldHaveLocation(pathPrefix)` | the `Location` path starts with the prefix; query and fragment are ignored | the `Uri` |
| `ShouldBeNoContent()` | 204 and an empty body | the response |
| `ShouldBeFile(contentType, fileName)` | 200, media type, `attachment` disposition, and the name from `filename*` (RFC 5987) or else `filename` | the bytes |
| `ShouldHaveHeader(name, value)` | a header on the response or its content, by case-insensitive name, with exactly that value | the response |
| `ShouldNotHaveHeader(name)` | no header of that case-insensitive name on the response or its content (`HttpClient` files `Expires` and other content headers there) | the response |
| `ShouldBeNoStore()` | what `HttpCacheHeaders.SetNoStore` writes: `Cache-Control: no-store`, `Pragma: no-cache`, `Expires` not in the future | the response |
| `ShouldHaveETag(quotedTag)` | a strong `ETag` equal to the quoted tag, such as `"v1"` | the response |

`T` is read with `JsonSerializerOptions.Web` (case-insensitive, camelCase). Pass a `JsonSerializerOptions`
for other naming, or a `JsonTypeInfo<T>` from a source-generated `JsonSerializerContext` for a
reflection-free read; only the `JsonTypeInfo<T>` overloads avoid reflection. The media type is compared
without parameters and ignoring case, and only `application/json` is accepted, not `+json` types.

A wrong status, media type, or body fails with an `XunitException` that states the expected and
actual values. Failures about the status or body quote at most 200 characters of a text body with
control characters flattened to spaces, and only the size of a binary body, so a failure never prints
a whole payload. Values of credential headers (`Authorization`, `Cookie`, `Set-Cookie`, and similar)
are never quoted. Every assertion has a `userMessage` overload, and the asynchronous ones leave the
response body readable afterwards.

## Request bodies over loopback HTTP

`GatedChunkContent` sends a caller-supplied body one released chunk at a time. Set
`declareLength: false` to let HTTP/1.1 use chunked transfer. Cancel a pending send before
disposing the content.

`LoopbackHttpBodyRequest` sends an HTTP/1.1 request with a declared length and a possibly
incomplete body to a loopback server. Use `ReadStatusLine` to observe the response to a stalled
body, or `Abort` to exercise a mid-body disconnect. Callers supply paths, headers, and form data.

## Raw upload clients

`RawChunkedHttpUpload` writes a chunked-transfer request by hand, one chunk at a time, and `RawHttpUpload` sends a
multipart request whose declared length exceeds what it writes, so a test can stall a body, finish it, or `Abort` it with a
TCP reset. `RawHttpUpload.Send` also takes any `HttpRequestMessage` with an absolute loopback address, so a test chooses the method and headers such as `If-Match`. `MultipartPayload.From` renders a `MultipartFormDataContent` to bytes with its content type, and `SlowUpload`
sends such a payload through an `HttpClient` with `GatedChunkContent`, releasing it chunk by chunk. All of them accept only
absolute HTTP loopback addresses and reject a line break in a header value. Pair them with `RequestLifetimeProbe` of
`SharedKernel.Testing.AspNetCore` to wait for the bytes the server has read.
