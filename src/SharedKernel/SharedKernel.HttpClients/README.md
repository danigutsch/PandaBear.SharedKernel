# PandaBear.SharedKernel.HttpClients

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Reusable HTTP client helpers, validation responses, defaults, and telemetry.

## Usage

HttpClient defaults (standard resilience without retries of unsafe methods, then service discovery, and telemetry) come from
`AddApplicationDefaults` in `PandaBear.SharedKernel.ServiceDefaults`. Use `HttpOutcomeMapper.Send` to map bounded HTTP responses into `HttpOutcome` or `HttpOutcome<T>`; `ContractHttpValidation` supports validation-error exceptions when that calling convention is required. `ProgressStreamContent` reports transferred bytes, while `UploadOperationState` tracks operation identity and terminal state. Keep credentials, endpoint configuration, and application retry policy in the consumer; propagate cancellation and retain response-size limits.

## Problem codes

`HttpOutcome.ProblemCode` and `HttpOutcome<T>.ProblemCode` are the machine-readable error code of a failed response: the `code` member of
its JSON problem body, as `PandaBear.SharedKernel.Results.AspNet` writes it. Use it when the status alone does not say what to do. For
example, a create with a caller-sent ID that is repeated after a lost answer gets a 409, and the code tells it from any other conflict:

```csharp
var outcome = await HttpOutcomeMapper.Send(client, request, HttpStatusCode.Created, validationProblemJson, ct);
if (outcome is { Kind: HttpOutcomeKind.Conflict, ProblemCode: "already_created" })
{
    return await LoadExisting(id, ct);
}
```

`CreateRequests.Send(client, request, id, validationProblemJson, ct)` does this for a create: it sends the request, expects 201 and, when the
answer is the 409 with the code `already_created`, sets `HttpOutcome.Location` to the request URI plus the caller-sent ID, so the caller can load
the existing record without composing the path. Other conflicts have no location.

The code is `null` when the response has none. The mapper reads it from responses with a status of 400 and above and a JSON content type,
at most 64 KiB (for a 400, the limit of the validation problem) and no more than `HttpClient.MaxResponseContentBufferSize`, within the
client timeout. It accepts 1 to 128 visible ASCII characters. A missing, malformed, oversized or unreadable body never changes the
outcome: it keeps its kind and status and has no code. The outcome, its message and the telemetry never contain the body, and the
telemetry does not contain the code. The server chooses the code, so compare it with the codes you know and do not show it.

## Conditional writes

A write with `If-Match` has two outcomes of its own. `HttpOutcomeKind.PreconditionFailed` (412) says that the resource changed after the
client read it and that nothing was stored: load it again and let the user reapply the edit. `HttpOutcomeKind.PreconditionRequired` (428)
says that the request sent no entity tag. `HttpOutcome<T>.ETag` is the tag of a read, to send back as it is. `WithoutValue()` converts an
`HttpOutcome<T>` to an `HttpOutcome` for code that only reports what happened.

```csharp
request.Headers.IfMatch.Add(EntityTagHeaderValue.Parse(read.ETag!));
HttpOutcome<Thing> outcome = await HttpOutcomeMapper.Send(client, request, HttpStatusCode.OK, thingJson, validationProblemJson, ct);
if (outcome.Kind == HttpOutcomeKind.PreconditionFailed)
{
    return await ReloadAndKeepEdit(ct);
}

return Report(outcome.WithoutValue());
```

## Standard resilience customization

Set `ServiceDefaultsOptions.ConfigureResilience` to customize the shared standard resilience
options without adding another handler. The callback configures defaults across clients; it does
not receive a per-client builder. Keep request-specific classification inside resilience predicates,
using the current request from `Polly.HttpResilienceContextExtensions.GetRequestMessage` rather
than capturing an ambient HTTP request during registration.

For example, `options.DisableRetryOnTooManyRequests()` makes a 429 answer final: it is neither
retried, which would spend more of a quota the server just reported exhausted, nor counted by the
circuit breaker, which would otherwise cut off every request to that server after a burst of quota
answers. Every other outcome goes to the predicates already configured. Pass a request predicate,
such as `request => request.RequestUri?.AbsolutePath.StartsWith("/api/public/") == true`, to limit
the rule to the routes of one quota-limited API; that classification stays application-owned. Automatic retries for unsafe HTTP methods
remain disabled after customization, including when a callback supplies a broader retry predicate.

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version. The code requires the package's target runtime; integration examples assume application-owned host/provider configuration.

```text
dotnet add package PandaBear.SharedKernel.HttpClients --version <validated-candidate-version> --source <private-candidate-feed>
```

```csharp
using System.Net;
using System.Text.Json.Serialization;
using SharedKernel.HttpClients;

public static class Example
{
    public static Task<HttpOutcome> Delete(HttpClient client, Uri item, CancellationToken ct)
        => HttpOutcomeMapper.Send(client,
            new HttpRequestMessage(HttpMethod.Delete, item),
            HttpStatusCode.NoContent,
            ClientJson.Default.ContractValidationProblemDto, ct);
}

[JsonSerializable(typeof(ContractValidationProblemDto))]
public partial class ClientJson : JsonSerializerContext;
```

## Stored records: edit conflicts and repeated creates

A form that edits an API record must not overwrite a change by someone else, and a form that creates a record with a caller-sent ID must
survive a lost reply. `IStoredRecord<TRequest>`, `IUpdatableRecord<TRequest>` and `ICreatedRecord<TRequest>` are the per-entity adapter that
your application writes (read the stored record as the form's values, compare two versions the way the API stores them, update with an
entity tag, create); the protocol is in `RecordEdit<TRequest>` and `RepeatedCreate<TRequest>`.

- `RecordEdit<TRequest>.Save` updates with the entity tag that the page loaded (`If-Match`). On a 412 it reads the record again: when the stored
  record already equals the form, the save is a success; when it is a version this form sent earlier (the reply was lost), it updates once more with
  the new tag; otherwise someone else changed it, nothing is stored, `ChangedByOthers` is `true` and the outcome is a conflict.
- `RepeatedCreate<TRequest>.Submit` creates. A conflict with a location (`AlreadyExisted`) means the API already has the record: when every attempt
  sent the same values it is a success, otherwise the stored record is read and `Status` says whether the latest values are stored
  (`None`), not stored because only an earlier version exists (`ChangesNotSaved`), or not stored because someone else changed it (`ChangedByOthers`).
  When the adapter is also an `IUpdatableRecord<TRequest>`, the next submit saves the changes through a `RecordEdit<TRequest>`.
- Use one instance for each form (`RecordEdit`) or for each record identifier (`RepeatedCreate`).

`CreateRequests.Send` is the create that finds the record again: a 409 whose problem code is `already_created` becomes a conflict whose
`Location` is the request address plus the ID, which `AlreadyExisted` recognizes. `PandaBear.SharedKernel.Blazor` has the notices that
show these states (`RepeatedCreateNotice`, `ChangedRecordNotice`).

## Streamed downloads

`HttpOutcomeMapper.SendStream` sends a request with `ResponseHeadersRead` and hands the success response, still unread, to a factory that
builds the owner (a file to stream on, for example). Everything else is mapped as `Send` maps it: a 400 keeps its validation errors, a failed
response its problem code, 404, 412 and 428 are outcomes of their own, a timeout or a transport failure is an outcome and caller cancellation is
rethrown. An optional media type makes another type on success an `UnsupportedContentType`. The response is disposed on every path except the
hand-over, including when the factory throws.

## Upload read failures

`HttpClient` reports an `IOException` from the request content as a transport failure, so a file that broke on the local disk looks like an
unreachable server. Wrap the file stream in `UploadSourceStream` (beside `ProgressStreamContent`), and after the send fails catch the exception
with `UploadSourceStream.TryGetReadFailure(exception, out var failure)` and rethrow `failure`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.HttpClients`. C# namespace: `SharedKernel.HttpClients`. Assembly/project identity: `SharedKernel.HttpClients`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## Explicit idempotent submissions

`IdempotentSubmission<T>` retains one callback and a generated, validated `IdempotencyKey` value when an HTTP outcome cannot
establish whether the server committed the command. `Retry` invokes that same callback with the
same key. `Submit` and `Retry` return null while a request is busy; a pending command rejects
replacement submissions. Terminal success, validation, missing-resource, authorization, conflict
and precondition outcomes release the pending command. Transport failures, timeouts and unusable response bodies
retain it. Exceptions and cancellation also preserve the pending command while releasing the busy flag.

Capture immutable input snapshots in the callback, use server-enforced idempotency, and keep operation
labels free of sensitive data. Retries are explicit; the helper never schedules background requests
and does not persist pending state across restart. UI presentation and business approval remain
consumer responsibilities.

## Streamed response ownership

Send the request with `HttpCompletionOption.ResponseHeadersRead` and pass the
response to `HttpResponseBody.ReadOrNotFound`. A successful response supplies its
stream and media type to the caller's owner factory. The caller disposes the returned
owner when streaming ends. HTTP 404 returns null. Exceptions and missing responses
release the upstream response, including failures when opening or accepting the body.
