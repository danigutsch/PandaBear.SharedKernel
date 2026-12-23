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
catalog version, when the visitor decided, `IsDecisionNeeded` and `PrivacySignalDenied`. `IsDecisionNeeded` is `false` when no
declaration requires consent, so a site whose features need none shows no banner. Gated senders ask `state.IsGranted(category)`.

| `ConsentOptions` | Default | Meaning |
| --- | --- | --- |
| `CookieName` | `consent` | Name of the consent cookie. |
| `Lifetime` | 182 days | How long the browser keeps the decision; greater than zero, at most 400 days. |
| `HonorPrivacySignals` | `true` | Treat `Sec-GPC: 1` and `DNT: 1` as a denial of every category except strictly necessary. |
| `EndpointPrefix` | `/consent` | Path prefix of the endpoints. |
| `DefaultReturnPath` | `/` | Where the visitor goes when `returnUrl` is missing or not local. |

The settings are checked when the host starts (`ValidateOnStart`), and a failure names the setting, never its value. Two
declarations that claim one cookie, including a feature that claims the consent cookie, also stop the host at start. Nothing is read
with the reflection-based configuration binder, so the package is trimming- and NativeAOT-safe.

## The consent cookie

`{catalog version}.{category mask}.{decided at, Unix seconds}`, for example `3f9a0c6d21b7e845.6.1770000000`: the 16 characters of
`PrivacyCatalog.Version`, the granted categories as a bit mask (bit `n` is the category with value `n`), and the time of the decision.
It is `HttpOnly`, `Secure`, `SameSite=Lax`, has the path base as its path, and lives for `Lifetime`. It is not signed: it holds only the
visitor's own choice, and changing it changes only what that visitor is shown.

- A stored version that is not the current catalog version counts as no decision, so the visitor is asked again after a feature that
  uses cookies is added or a declaration changes.
- A value that is missing, malformed, out of range or tampered with counts as no decision. It never throws and is never logged.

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
`sharedkernel.consent.cookies.blocked` (tag `sharedkernel.consent.category`) and `sharedkernel.consent.decisions` (tag
`sharedkernel.consent.decision`); event ids `4700`-`4799`. See [telemetry](../../../docs/telemetry.md).

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AspNetCore.Consent`. C# namespace: `SharedKernel.AspNetCore.Consent`. Assembly/project identity:
`SharedKernel.AspNetCore.Consent`. It depends on the ASP.NET Core shared framework and `PandaBear.SharedKernel.Privacy`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private
feed. This README does not imply availability on nuget.org.
