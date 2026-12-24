# SharedKernel.AspNetCore.Consent

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Consent for ASP.NET Core that is derived from the application's privacy catalog
([`PandaBear.SharedKernel.Privacy`](../SharedKernel.Privacy/README.md)). The catalog says what each active feature stores in the
browser; this package asks the visitor only for what the catalog says needs consent, remembers the answer for the catalog version it
answered, and keeps every cookie that was not declared, or not consented to, off the response.

## Usage

How the catalog, the banner, the audit, the policy page and the tests fit together is in [Privacy and consent](../../../docs/privacy-and-consent.md); a runnable site is in the [sample](../../../samples/PrivacyConsent/PrivacyConsent.Sample/README.md).

```csharp
using SharedKernel.AspNetCore.Consent;

builder.AddConsent(options => options.Lifetime = TimeSpan.FromDays(182));

var app = builder.Build();
app.UseConsent();   // first, so it sees the final response
app.MapConsent();   // POST /consent/accept, /consent/reject, /consent/save
```

Features that set cookies register their declarations with `services.AddProcessingDeclaration(...)` from their own `AddX()`
extension. `AddConsent` declares its own cookie as a strictly necessary cookie of the catalog and, with it, the antiforgery cookie
family (`.AspNetCore.Antiforgery.*`) that the endpoints need.

A banner or preferences page is the application's markup. It posts a form to one of the endpoints with the antiforgery token and a
`returnUrl`, and decides whether to render from `IConsentAccessor`:

```razor
@inject IConsentAccessor Consent
@if (Consent.GetState(Context).IsDecisionNeeded) { /* render the banner form */ }
```

| Endpoint (POST) | Stores |
| --- | --- |
| `/consent/accept` | every category that a declaration requires consent for |
| `/consent/reject` | strictly necessary only |
| `/consent/save` | the categories named by the repeated form field `categories` (for example `Analytics`); a name that is not a category that needs consent is ignored |

`IConsentAccessor.GetState(HttpContext)` returns a `ConsentState`: the granted categories (`StrictlyNecessary` is always one), the
catalog version, when the visitor decided, `IsDecisionNeeded`, `PrivacySignalDenied` and `RecordId` (see
[Consent records](#consent-records)). Reading the state changes nothing on the response. `IsDecisionNeeded` is `false` when no
declaration requires consent, so a site whose features need none shows no banner. Gated senders ask `state.IsGranted(category)`.

| `ConsentOptions` | Default | Meaning |
| --- | --- | --- |
| `CookieName` | `consent` | Name of the consent cookie. |
| `Lifetime` | 182 days | How long the browser keeps the decision; greater than zero, at most 400 days. |
| `HonorPrivacySignals` | `true` | Treat `Sec-GPC: 1` and `DNT: 1` as a denial of every category except strictly necessary. |
| `EndpointPrefix` | `/consent` | Path prefix of the endpoints. |
| `DefaultReturnPath` | `/` | Where the visitor goes when `returnUrl` is missing or not local. |
| `NoticeVersion` | none | The application's label of the banner and notice text shown, copied to each consent record; 1 to 64 letters, digits, `.`, `_` or `-`. |
| `RecordTimeout` | 2 seconds | The longest a decision waits for the consent record store; greater than zero, at most 30 seconds. |

The settings are checked when the host starts (`ValidateOnStart`), and a failure names the setting, never its value. Two
declarations that claim one cookie, including a feature that claims the consent cookie, also stop the host at start. Nothing is read
with the reflection-based configuration binder, so the package is trimming- and NativeAOT-safe.

## The operator profile

`builder.AddOperatorProfile()` reads the `OperatorProfile` section and registers the `OperatorProfile` singleton that the privacy notice
components render. It does not need `AddConsent`. The settings, with an example, are in
[Privacy and consent](../../../docs/privacy-and-consent.md#the-operator-profile-and-the-privacy-notice).

The profile is checked when the host starts, and one `OptionsValidationException` names every wrong setting, never its value:

| Problem | Development | Other environments |
| --- | --- | --- |
| A required value is missing or blank | the host starts and the notice shows a "not configured" marker | the host stops |
| A declared processor outside `Regions` has no `Transfers` entry | the same | the host stops; the message names the processor from its declaration |
| A declared feature that needs no consent has no `LegalBases` entry | the same | the host stops; the message names the feature from its declaration |
| A value is invalid: not an e-mail address, not an absolute `https` address, not a positive period (a time span such as `30.00:00:00`, or months or years such as `P13M` and `P5Y`), not a known regime, safeguard or legal basis | the host stops | the host stops |
| `Localized` has a section that names no culture, a key that cannot differ by culture, or an entry the profile does not have | the host stops | the host stops |

## The consent cookie

`{catalog version}.{category mask}.{decided at, Unix seconds}`, for example `3f9a0c6d21b7e845.6.1770000000`: the 16 characters of
`PrivacyCatalog.Version`, the granted categories as a bit mask (bit `n` is the category with value `n`), and the time of the decision.
It is `HttpOnly`, `Secure`, `SameSite=Lax`, has the path base as its path, and lives for `Lifetime`. It is not signed: it holds only the
visitor's own choice, and changing it changes only what that visitor is shown. With a [consent record store](#consent-records) the
value has a fourth part, the id of the record: `3f9a0c6d21b7e845.6.1770000000.Zk3vJ0n1Qy2mB8sT5uX7wA`. Both shapes are read, with or
without a store.

- A stored version that is not the current catalog version counts as no decision, so the visitor is asked again after a feature that
  uses cookies is added or a declaration changes.
- A value that is missing, malformed, out of range or tampered with counts as no decision, and so does one whose fourth part is not 22
  characters of the base64url alphabet. It never throws and is never logged. Nothing longer than 64 characters is parsed; the longest
  value the package writes has 55.

## Consent records

The cookie is not proof of consent: the visitor's browser holds it and can change it. To be able to demonstrate consent, register a
store, and each decision at the endpoints is written to it:

```csharp
builder.AddConsent(options => options.NoticeVersion = "2.1");
builder.Services.AddConsentRecordStore<MyConsentRecordStore>();   // singleton; the first registration stays
```

```csharp
public interface IConsentRecordStore
{
    ValueTask Record(ConsentRecord record, CancellationToken cancellationToken);
}
```

| `ConsentRecord` | Holds |
| --- | --- |
| `Id` | 128 random bits as 22 characters of unpadded base64url, safe in an address. |
| `At` | When the visitor decided, in UTC. |
| `CatalogVersion` | `PrivacyCatalog.Version` at the decision, which identifies what was asked. |
| `Granted` | The categories that need consent and that the visitor granted; empty after a rejection. |
| `Action` | `ConsentAction.AcceptAll`, `RejectAll` or `Selection`. |
| `NoticeVersion` | `ConsentOptions.NoticeVersion` at the decision, or `null`. |

A record holds no IP address, no user agent and no account identifier. Its id is written into the consent cookie and is returned by
`ConsentState.RecordId`, so a page can show it to the visitor, who can quote it to ask about their record. The id in a cookie proves
nothing by itself, since the cookie is not signed: look the record up in the store.

- **Off by default.** Without a registered store nothing is recorded, and the cookie has three parts.
- **The application owns the storage.** It chooses where the records are kept, for how long and on which legal basis. Keeping them is
  itself processing of personal data, which the privacy notice has to name. No store ships with this package.
- **Consent is never honoured without its record.** The request waits for `Record` at most `RecordTimeout`. When the store throws or
  the wait runs out, `sharedkernel.consent.records.failed` counts it and event 4702 logs the exception type only
  (`System.TimeoutException` for a wait that ran out). The visitor's request never fails: the answer is the usual redirect. What is
  stored depends on the decision:
    - A decision that grants at least one category is not stored. No consent cookie is written, a consent cookie the browser sent is
      expired, and no other cookie is expired, so the visitor sees the banner again and nothing that needs consent runs. Alert on the
      counter: while the store is down, nobody can consent.
    - A decision that grants nothing ("reject all", or a selection without a category) is stored in the cookie without a record id,
      and the cookies of the denied categories are expired as usual. A refusal needs no proof, and the visitor is not asked again.
- **Enabling a store does not ask existing visitors again.** A decision made without a store has no record until its cookie expires
  or the catalog version changes.
- **What a record does not show.** It does not hold the text of the banner. Keep each wording under the label you set as
  `NoticeVersion`, and each catalog under its version (the approved catalog snapshot of the tests is one way), to show what the
  visitor answered.

## Caching

A page whose content follows the visitor's consent must not be served from a shared cache to a visitor who chose otherwise. Everything
that renders by `ConsentState` calls `HttpContext.VaryByConsent()`:

```csharp
context.VaryByConsent();   // Vary: Cookie, Sec-GPC, DNT
if (consent.GetState(context).IsGranted(ConsentCategory.Analytics)) { /* render the tag */ }
```

It adds `Cookie`, `Sec-GPC` and `DNT` to `Vary`, keeps the values already there and adds none twice. `UseDefaultPublicCaching` of
`PandaBear.SharedKernel.HttpCaching.AspNetCore` leaves a response that varies by `Cookie` without its `public` header. It does nothing
when no declaration requires consent, so a site whose features need none stays cacheable, and nothing when the response has started or
already varies by `*`. `IConsentAccessor.GetState` does not call it: a server-side sender reads the state without changing the page.
The components of `PandaBear.SharedKernel.Blazor.Consent` call it themselves.

## Privacy signals

With `HonorPrivacySignals` on, a request with `Sec-GPC: 1` or `DNT: 1` and no valid decision of the visitor denies every category
except strictly necessary, and `IsDecisionNeeded` is `false` because the browser already answered. A decision that the visitor makes
afterwards through the endpoints wins over the signal.

## Cookie audit

`UseConsent` checks every `Set-Cookie` before the response leaves (after the pipeline returned, or when the response starts if the
handler starts it early):

| Cookie | Development and Testing | Other environments |
| --- | --- | --- |
| not covered by the catalog | throws `InvalidOperationException` naming the cookie | stays, `sharedkernel.consent.cookies.undeclared` counts it, its **name** is logged once (event 4701) |
| covered, category not granted | removed, `sharedkernel.consent.cookies.blocked` counts it | removed, counted |
| covered, category granted | stays | stays |

Cookie values are never logged and never a tag. A `Set-Cookie` that expires a cookie (`expires=Thu, 01 Jan 1970`) is never removed by the audit.

## Withdrawal

Removing a cookie from a response does not delete one that the browser already holds, so a decision that denies a category expires
the cookies of it. On `reject`, `save` and withdrawal, each cookie the request sent whose name the catalog covers (a prefix such as
`_ga_` included), whose category is not strictly necessary and is not granted by the decision, gets a `Set-Cookie` that expires it
(`Path=/`, `Secure`, `SameSite=Lax`). `accept` expires nothing. A cookie the catalog does not cover is left alone, and so are the
consent cookie and the antiforgery cookie (strictly necessary). A cookie that a third-party script set on a parent domain
(`Domain=.example.com`) cannot be removed by this code, since the browser matches the domain and the server does not know it. The
expiry is this package's best practice; no cited regulator text requires it.

## Security notes

- The endpoints accept only `POST` with a form body and validate the antiforgery token (`400` otherwise); they store nothing and set no
  cookie on failure.
- The redirect target is the form's `returnUrl` only when it is a plain local path: it starts with a single `/`, has no `//` or `/\`
  start, no backslash or control character, and is at most 2048 characters. Anything else, such as `https://evil.example` or
  `//evil.example`, goes to `DefaultReturnPath`. The path base is added, and the answer is `303`.
- The consent cookie name and lifetime, the endpoint prefix and the default path are validated; none of the failure messages repeats a
  configured value.

## Telemetry

Meter `SharedKernel.AspNetCore.Consent` (`ConsentTelemetry.MeterName`) with `sharedkernel.consent.cookies.undeclared`,
`sharedkernel.consent.cookies.blocked` (tag `sharedkernel.consent.category`), `sharedkernel.consent.decisions` (tag
`sharedkernel.consent.decision`) and `sharedkernel.consent.records.failed`; event ids `4700`-`4799` (4701 undeclared cookie, 4702
consent record not stored). No measurement or log entry carries a cookie value or a record id. See
[telemetry](../../../docs/telemetry.md).

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AspNetCore.Consent`. C# namespace: `SharedKernel.AspNetCore.Consent`. Assembly/project identity:
`SharedKernel.AspNetCore.Consent`. It depends on the ASP.NET Core shared framework and `PandaBear.SharedKernel.Privacy`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private
feed. This README does not imply availability on nuget.org.
