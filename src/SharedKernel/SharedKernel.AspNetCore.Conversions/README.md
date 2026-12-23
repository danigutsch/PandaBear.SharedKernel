# SharedKernel.AspNetCore.Conversions

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Server-side conversion events for ASP.NET Core, sent only when the visitor consented. Application code reports a conversion with
`IConversionSender.Send(HttpContext, ConversionEvent)`; the sender asks `IConsentAccessor`
(`PandaBear.SharedKernel.AspNetCore.Consent`) whether the visitor consented to the category of each target and puts the event on that
target's bounded queue, and a background loop per target sends it. Two targets are built in, Google Analytics 4 and Meta, and any other
service is a class that implements `IConversionTarget`.

**This supplements the Google tag (gtag) and the Meta Pixel in the browser and does not replace them.** Google states that the
Measurement Protocol is meant to augment gtag, Tag Manager and Firebase collection, and the server event reaches Google Analytics only
through the `client_id` that the Google tag kept in the visitor's `_ga` cookie. Without the tag there is no `client_id` and nothing is
sent. This package does not set a cookie or add a script.

## Usage

```csharp
using SharedKernel.AspNetCore.Consent;
using SharedKernel.AspNetCore.Conversions;

builder.AddConsent();
builder.AddConversions().AddGa4().AddMeta();

app.MapPost("/orders/{id}/paid", (HttpContext context, IConversionSender conversions, TimeProvider timeProvider, string id) =>
{
    var purchase = new ConversionEvent("purchase", eventId: $"order-{id}", sourceUrl: new Uri("https://example.com/checkout/done"), time: timeProvider.GetUtcNow(), value: 19.90m, currency: "EUR")
        .WithEmail(customerEmail);
    conversions.Send(context, purchase);
    return Results.NoContent();
});
```

- `AddConversions(configure)` registers `IConversionSender` and the settings every target shares (`ConversionOptions`, checked when the
  host starts) and returns a `ConversionBuilder`. It needs `AddConsent()`.
- `.AddGa4(connectionName = "ga4")` adds Google Analytics 4 when `ConnectionStrings:ga4` is present, in the form
  `MeasurementId=G-XXXXXXXXXX;ApiSecret=<secret>`, with `;Region=EU` to collect in the EU.
- `.AddMeta(connectionName = "meta")` adds Meta's Conversions API when `ConnectionStrings:meta` is present, in the form
  `DatasetId=<pixel id>;AccessToken=<token>`.
- A target is added only when its setting is present, like the OTLP exporter of the service defaults. A blank connection string counts
  as absent; one that is present but malformed stops the host at start with an `OptionsValidationException` that names the key and
  never repeats the value. Without a setting there is no target, no declaration in the privacy catalog, no queue and no background
  service.
- Nothing is read with the reflection-based configuration binder and the bodies are serialized by source-generated contexts, so the
  package is trimming- and NativeAOT-safe.

| `ConversionOptions` | Default | Meaning |
| --- | --- | --- |
| `QueueCapacity` | 1000 | Events waiting for each target, 1 to 100 000. A full queue drops and counts for that target. |
| `ShutdownTimeout` | 5 seconds | How long stopping the host keeps sending what is queued, at most one minute. |

## The event

`ConversionEvent` has a `Name` (a letter, then letters, digits or underscores, at most 40 characters: the Google Analytics 4 limit),
a required `EventId` chosen by the caller, a `Time` (the sender drops an event older than 72 hours), the `SourceUrl` of the page (its user info, query and
fragment are dropped), an optional `Value` with its ISO 4217 `Currency`, and optional hashed user data.

`WithEmail` and `WithPhone` keep only SHA-256 hashes, as lower-case hexadecimal, one in the form each service matches on, because Meta
and Google normalise differently. Give the phone number with its country code and without an international call prefix such as `00`.

| Value | `HashedEmail`, `HashedPhone` (Meta) | `GoogleHashedEmail`, `GoogleHashedPhone` (Google) |
| --- | --- | --- |
| e-mail address | trimmed and lower-cased | lower-cased, without white space and, for `gmail.com` and `googlemail.com`, without the dots before the `@` |
| phone number | its digits only | `+` and its digits, which is E.164 when the number has its country code |

The plain value is never stored, logged or sent, and `ToString` prints the event name only. Never log a `ConversionDelivery`, which
carries the visitor's address and browser identifiers.

## Consent

Each target declares the category it needs, and the sender sends an event to it only when that category is granted. Otherwise the
event is dropped and counted with the reason `no_consent`; it is never sent anonymised.

| Target | Category | Read from the request |
| --- | --- | --- |
| Google Analytics 4 | `Analytics`; the hashed e-mail address and phone number also need `Marketing` | the `_ga` cookie, only when `Analytics` is granted |
| Meta | `Marketing` | the `_fbp` and `_fbc` cookies, the client address and the `User-Agent`, only when `Marketing` is granted |

A visitor who sent `Sec-GPC: 1` or `DNT: 1` and made no explicit decision has granted neither category, so nothing is sent. The sender
reads only the visitor's own first-party cookies of the request. An event the target cannot send, such as one without a `_ga` cookie,
is dropped and counted with the reason `no_identifier`.

Each added target registers its `ProcessingDeclaration` in the privacy catalog, so the consent banner and the privacy notice list it:
Google Analytics 4 under `Analytics` and Meta under `Marketing`, each with a processor that is not self-hosted and sits outside the EU
and Brazil, which the catalog flags for the notice.

## Google Analytics 4

Events go to the [Measurement Protocol](https://developers.google.com/analytics/devguides/collection/protocol/ga4/reference).

| Collection address | Value | Chosen by |
| --- | --- | --- |
| `Ga4ConversionTargetOptions.DefaultEndpoint` | `https://www.google-analytics.com/mp/collect` | the default |
| `Ga4ConversionTargetOptions.EuEndpoint` | `https://region1.google-analytics.com/mp/collect`, which Google documents for data collected in the EU | `Region=EU` in the connection string, or `Endpoint = Ga4ConversionTargetOptions.EuEndpoint` |
| any other | an absolute https address without user info, query or fragment | `Endpoint` |

- `Region` is optional and case-insensitive, and `EU` is its only value: any other value stops the host at start. An `Endpoint` set in
  code (`AddGa4(configure: options => options.Endpoint = ...)`) wins over the region of the connection string. An address that is not
  absolute https stops the host at start.
- `UseValidationServer = true` sends to the path `/debug/mp/collect` on the host of `Endpoint`, Google's
  [validation server](https://developers.google.com/analytics/devguides/collection/protocol/ga4/validating-events). It checks a request
  and records nothing, so no event reaches a report: use it while developing only. The target does not read the validation messages of
  the answer; read them with a tool that shows the response.
- The `client_id` is the last two numbers of the `_ga` cookie (`GA1.1.<random>.<first visit>` gives `<random>.<first visit>`), which
  is how the event joins the browser's gtag data. This reading of the cookie is a widely used convention that Google does not
  document: Google states only that the `client_id` should match the one its tag generated. A cookie of another form gives no
  `client_id`, and the event is dropped as `no_identifier`. The `session_id` is not generated: Google advises against synthetic ones.
- Each request carries the events of one browser with the same user data, at most 25 (Google's limit), so more events are split into
  several requests. An event has three parameters (`value`, `currency`, `event_id`), far below the limit of 25, and its name has at most
  40 characters.
- Each request carries `consent` with `ad_user_data` and `ad_personalization`, `GRANTED` when `Marketing` is granted and `DENIED`
  otherwise.
- Every event has its own `timestamp_micros`. Google accepts events up to 72 hours old, and events meant to join gtag data should reach
  Google within 48 hours of the browser event, which the bounded queue keeps to seconds. Register `event_id` as a custom dimension in
  Google Analytics to report on it.
- With `Marketing` granted, a request carries [`user_data`](https://developers.google.com/analytics/devguides/collection/ga4/uid-data)
  with `sha256_email_address` and `sha256_phone_number`, each an array of the one hash the event has. Without `Marketing`, or without an
  e-mail address and phone number, the request has no `user_data` field. Google recommends sending `user_id` with `user_data`; this
  target sends neither `user_id` nor the address fields of `user_data`.
- `Marketing` counts as granted only when the privacy catalog has a declaration in that category, because the banner asks only for the
  categories that are declared. This target declares `Analytics` only, so an application whose sole declarations are of this target
  sends `ad_user_data` and `ad_personalization` as `DENIED` and no `user_data`; another feature, such as the Meta target or an
  advertising tag, has to declare `Marketing`.
- The declaration of this target in the privacy catalog lists the hashed e-mail address and phone number among its data categories.
  `PrivacyCatalog.Version` is derived from the declarations, so a release of this package that changes the declaration changes the
  version, and every visitor of an application that uses this target is asked for consent again.
- The API secret is part of the request address, as Google requires. It never reaches a log, an exception message or the browser, the
  client redacts logged header values, and log entries carry the target name, a status code or an exception type name only. HTTP client
  instrumentation, such as the OpenTelemetry one of the service defaults, can record the full address as `url.full` unless it redacts the
  `api_secret` query value; configure it to, or do not export those traces.
- The Measurement Protocol answers `2xx` even for a malformed event, so a `2xx` means received, not accepted. Validate a new event
  against Google's validation server while developing.

## Meta Conversions API

Events go to `https://graph.facebook.com/{version}/{dataset id}/events`. The Graph API version is
`MetaConversionTargetOptions.GraphApiVersion`, `v26.0` by default (`MetaConversionTargetOptions.DefaultGraphApiVersion`): the latest version in Meta's
[list of Graph API versions](https://developers.facebook.com/docs/graph-api/changelog/versions). Set `GraphApiVersion` to move to another
version; Meta states that it supports every version for at least two years, so move it deliberately.

Each event is a server event with `event_name`, `event_time` (seconds), `event_id`, `event_source_url`, `action_source` `website`,
`user_data` and, with a value, `custom_data` (`value`, `currency`). `user_data` has the hashed e-mail address (`em`) and phone number
(`ph`) when set, and, because `Marketing` is granted, `fbp`, `fbc`, `client_ip_address` and `client_user_agent`. An event with none of
them is dropped as `no_identifier`. Up to 1000 events share a request.

The access token travels in the JSON body, not in the address, so no address in a log or trace carries it. It never reaches a log, an
exception message or the browser.

### Deduplication contract

Meta keeps one of two events with the same `event_id` and `event_name`, so a browser Pixel event and the server event of one
conversion count once. Expose `ConversionEvent.EventId` to the page and use it as the Pixel's `eventID` (for example
`fbq('track', 'Purchase', {...}, {eventID: '<EventId>'})`), and send the server event under the matching name: Meta matches standard
names by their exact spelling, so use the same event name on both sides. Meta's deduplication window is 48 hours; the page of the
documentation read while writing this package states the `event_id` plus `event_name` rule and not the window. Google Analytics 4 has
no such general rule: for purchases it deduplicates on `transaction_id`, so pass the same `EventId` to gtag as `transaction_id`.

### Not verified

Meta's Business Tools terms and consent requirements for server events were **not verified** while writing this package, nor was a
live call to the Conversions API made. Check the current terms, the consent rules that apply to the operator's visitors and the
processor's data-transfer terms before production use.

## Delivery

`Send` never waits and never fails the request because of a target. Each target has its own bounded queue and its own background loop,
which takes up to 100 waiting events at a time and calls `IConversionTarget.Send`, so a slow or broken target delays or loses only its
own events. Both targets send through named `HttpClient`s (`Ga4ConversionBuilderExtensions.HttpClientName`,
`MetaConversionBuilderExtensions.HttpClientName`), so the host's HTTP client defaults apply; with `PandaBear.SharedKernel.ServiceDefaults`
that is the standard resilience handler, which never retries a `POST`.

An event is dropped for one target and counted on the counter `sharedkernel.conversions.events.dropped` of the meter
`SharedKernel.AspNetCore.Conversions` (registered by `AddInstrumentation`) with the tags `sharedkernel.conversions.target` and
`sharedkernel.conversions.reason`:

| Reason value | When | Logged |
| --- | --- | --- |
| `no_consent` | the visitor did not consent to the target's category | no |
| `no_identifier` | the request has no identifier the target needs | no |
| `expired` | the event is older than 72 hours when it is sent | no |
| `queue_full` | the target's queue is full | no |
| `rejected` | the target answered other than 2xx | warning `4801` `ConversionSendRejected` with the target and the status code |
| `send_failed` | the send failed or timed out | warning `4802` `ConversionSendFailed` with the target and the full exception type name |
| `shutdown` | it came after the host began stopping, or was still queued or in flight when `ShutdownTimeout` ended | warning `4803` `ConversionsUnsentAtShutdown` with the count and the target |

A failed call is counted for every event of that call. `ConversionTelemetry` names the meter, counter, tags, reasons and event ids.

## Adding another target

Implement `IConversionTarget` (`Name`, `Category`, `CanSend`, `Send`) and add it from an extension that reads the target's own setting,
with `ConversionBuilder.AddTarget`. Report a failure by throwing: an `HttpRequestException` with a status code counts as `rejected`,
anything else as `send_failed`; the message is never logged. Never log a `ConversionDelivery`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AspNetCore.Conversions`. C# namespace: `SharedKernel.AspNetCore.Conversions`. Assembly/project
identity: `SharedKernel.AspNetCore.Conversions`. It depends on the ASP.NET Core shared framework, `SharedKernel.Privacy` and
`SharedKernel.AspNetCore.Consent` only.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private
feed. This README does not imply availability on nuget.org.
