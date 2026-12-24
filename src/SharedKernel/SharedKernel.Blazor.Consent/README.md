# SharedKernel.Blazor.Consent

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Accessible Razor components that ask for consent and keep third-party tags quiet until it is given. They derive everything from the
application's privacy catalog ([`PandaBear.SharedKernel.Privacy`](../SharedKernel.Privacy/README.md)) and use the endpoints and
`IConsentAccessor` of [`PandaBear.SharedKernel.AspNetCore.Consent`](../SharedKernel.AspNetCore.Consent/README.md). They work with
static server-side rendering and need no JavaScript and no interactive render mode: they read the cascading `HttpContext`, so an
interactive circuit throws `InvalidOperationException` that says so.

## Install

Replace the placeholders with an actually validated candidate version and its local/private feed. Registry publication remains deferred.

```text
dotnet add package PandaBear.SharedKernel.Blazor.Consent --version <validated-candidate-version> --source <candidate-feed>
```

## Usage

```csharp
builder.AddConsent();
builder.Services.AddGoogleTag(options => options.MeasurementId = builder.Configuration["Google:MeasurementId"]);
builder.Services.AddMetaPixel(options => options.PixelId = builder.Configuration["Meta:PixelId"]);
app.UseConsent();
app.MapConsent();
```

```razor
@using SharedKernel.Blazor.Consent

<head>
    <link rel="stylesheet" href="_content/PandaBear.SharedKernel.Blazor.Consent/consent.css" />
    <GoogleTag Nonce="@_nonce" />
    <MetaPixel Nonce="@_nonce" EventId="@_pageViewId" />
</head>
<body>
    <ConsentBanner />
    <footer><a href="/privacy/cookies">Cookie preferences</a></footer>
</body>
```

Put `<ConsentPreferences />` and `<CookiePolicyTable />` on the pages a footer link and the privacy policy point to, and
`<PrivacyNotice />` on the page of the privacy notice.

### Caching

`ConsentBanner`, `ConsentPreferences`, and `GoogleTag` and `MetaPixel` when they have an id, render differently for each visitor. Each
calls `HttpContext.VaryByConsent()` of `PandaBear.SharedKernel.AspNetCore.Consent`, which adds `Vary: Cookie, Sec-GPC, DNT` when some
declaration needs consent. `UseDefaultPublicCaching` then leaves the page without its `public` header, so a shared cache never serves
the page of a visitor who consented, with the tag loaders, to one who refused. A site whose catalog needs no consent gets no `Vary`
and stays cacheable, and so does a page that holds only `CookiePolicyTable`. A page that shows the banner also carries the antiforgery
token, and antiforgery marks it `no-cache, no-store`. Markup of your own that follows `ConsentState` calls `VaryByConsent()` itself.

### ConsentBanner

Renders only while `IConsentAccessor` says `IsDecisionNeeded`: some declaration needs consent, the visitor has no valid decision for the
current catalog version, and no honoured privacy signal answered. It is a non-modal `role="dialog"` named by its heading and described by
its text; it moves no focus and traps none.

- Child content renders below the description and above the buttons, in `consent-banner__more`. Put the links to the cookie policy
  and the privacy notice there, so the visitor can read them before deciding:
  `<ConsentBanner><a href="/cookies">Cookie policy</a></ConsentBanner>`.
- "Accept all", "Reject all" and "Choose" share one class and one style, so none is more prominent. "Choose" is a native `details`
  element that opens a `fieldset` with a checkbox for each category that the catalog needs consent for
  (`PrivacyCatalog.CategoriesRequiringConsent`), none checked, and a button that saves the choice.
- The form posts to `{PathBase}{ConsentOptions.EndpointPrefix}/accept`, `/reject` and `/save` with the antiforgery token
  (`<AntiforgeryToken />`) and a `returnUrl` field of the current path and query.

### ConsentPreferences

A form to change or withdraw consent, for a link in the footer. It renders whenever some category needs consent, with the categories the
visitor allows now checked, a "save" button and a "withdraw" button that posts to `/reject`. It renders nothing when nothing needs consent.

### CookiePolicyTable

For each category that the catalog declares: a table of its cookies (name, purpose, lifetime, and who sets it: the processor, "This
site" or "Third party") and a table of its processors (region, purpose, data sent, retention and the privacy notice link). Both have
captions, column and row headers, and sit in a focusable scroll region so a narrow screen can scroll them with the keyboard.
Browser storage keys other than cookies are not listed.

### PrivacyNotice

`<PrivacyNotice PreferencesHref="/privacy/cookies" />` renders a privacy notice from the `OperatorProfile` that
`builder.AddOperatorProfile()` registers and from the catalog. It needs no HTTP context. The page supplies the `h1`, and any text that
neither source knows.

| Section component | Renders |
| --- | --- |
| `ControllerSection` | legal name, postal address, identification lines in order, contact e-mail |
| `DataProtectionOfficerSection` | only when an officer is configured: name when set, contact e-mail |
| `RepresentativeSection` | only when a representative is configured: name, postal address, contact e-mail |
| `ProcessingSection` | each declaration: purpose, legal basis (consent, or the configured one with the interest pursued), data categories, browser storage with lifetimes, recipient, retention |
| `RecipientsSection` | each declared processor with its region and privacy notice |
| `TransfersSection` | only when a declared processor is outside `Regions` or a transfer is configured: destination, safeguard, link to a copy |
| `RetentionSection` | only when a period is configured: server logs, when set, and the other periods |
| `RightsSection` | for each configured regime, the rights it names, and the contact e-mail |
| `WithdrawalSection` | only when a declaration needs consent: a link to `PreferencesHref`, the page that holds `ConsentPreferences` |
| `AuthoritiesSection` | each supervisory authority, linked to its complaint page, with its region |

To reorder the sections or put text between them, place the section components instead of `PrivacyNotice`. Each takes `Texts`, `Class`,
`HeadingLevel` (1 to 5, default 2; headings inside a section are one level below) and HTML attributes. Each is a region named by its
heading, whose id is `privacy-notice-<name>`, so use a section once per page. The operator's
own texts come from the profile of `CultureInfo.CurrentUICulture` (`OperatorProfile.For`), whatever `Texts` holds, so set the UI culture of
the request to the language of the page. Purposes, data categories and processor regions go through
[`DeclaredText`](#texts-of-declarations).

### OperatorIdentification

`<OperatorIdentification />` renders the identification lines of the `OperatorProfile` on their own, for a page footer: a description list
in the texts of `CultureInfo.CurrentUICulture`, or nothing when the profile has no line. It takes `Class` and HTML attributes, and needs
`builder.AddOperatorProfile()` but no catalog, no HTTP context and no script. It inherits the colours of its surroundings.

### Texts

Every component takes `Texts`, a `ConsentTexts`. Without it the words of `CultureInfo.CurrentUICulture` are used: English and
Brazilian Portuguese (`pt-BR`) ship as resource files, and any other culture falls back to English. Replace words, or supply a
language, by key:

```razor
<ConsentBanner Texts="@ConsentTexts.For(CultureInfo.CurrentUICulture, new Dictionary<string, string> { ["AcceptAll"] = "Allow all" })" />
```

An unknown key or a blank word throws `ArgumentException`. Keys: `BannerTitle`, `BannerDescription`, `AcceptAll`, `RejectAll`, `Choose`,
`ChooseLegend`, `SaveChoices`, `PreferencesTitle`, `PreferencesDescription`, `WithdrawAll`, `CurrentStatusGranted` (`{0}` the allowed
categories), `CurrentStatusNone`, `Category.<Category>.Name` and `Category.<Category>.Description` for each `ConsentCategory`,
`PolicyColumnName`, `PolicyColumnPurpose`, `PolicyColumnLifetime`, `PolicyColumnProvider`, `PolicyColumnProcessor`, `PolicyColumnRegion`,
`PolicyColumnData`, `PolicyColumnRetention`, `PolicyFirstParty`, `PolicyThirdParty`, `PolicyCookiesCaption` and
`PolicyProcessorsCaption` (`{0}` the category), `PolicyNoticeLink`, `PolicySelfHosted` (`{0}` the processor), `PolicyNothing`, and
`Lifetime.Session`, `Lifetime.Minute`, `Lifetime.Minutes`, `Lifetime.Hour`, `Lifetime.Hours`, `Lifetime.Day`, `Lifetime.Days`,
`Lifetime.Month`, `Lifetime.Months`, `Lifetime.Year`, `Lifetime.Years` (`{0}` the number) and `Lifetime.Unknown`.

Keys of the privacy notice: `Notice.NotConfigured`, `Notice.Name`, `Notice.PostalAddress`, `Notice.Email`, `Notice.Controller.Title`,
`Notice.Controller.Description`, `Notice.Officer.Title`, `Notice.Officer.Description`, `Notice.Representative.Title`,
`Notice.Representative.Description`, `Notice.Processing.Title`, `Notice.Processing.None`, `Notice.Processing.Data` (`{0}` the
categories), `Notice.Processing.Browser` (`{0}` the names and lifetimes), `Notice.Processing.Basis`, `Notice.Processing.Consent`,
`Notice.Processing.Interest`, `Notice.Processing.Recipient` (`{0}` the processor), `Notice.Processing.Retention` (`{0}` the period),
`Notice.Recipients.Title`, `Notice.Recipients.Description`, `Notice.Recipients.None`, `Notice.Transfers.Title`,
`Notice.Transfers.Description`, `Notice.Transfers.Copy`, `Notice.Retention.Title`, `Notice.Retention.ServerLogs`,
`Notice.Rights.Title`, `Notice.Rights.Contact`, `Notice.Withdrawal.Title`, `Notice.Withdrawal.Description`, `Notice.Withdrawal.Link`,
`Notice.Authorities.Title`, `Notice.Authorities.Description`, `LegalBasis.<Basis>` for each `LegalBasis`, `Safeguard.<Safeguard>` for
each `TransferSafeguard`, and for each `PrivacyRegime` `Regime.<Regime>.Name` and `Regime.<Regime>.Right.<Right>`.

#### Texts of declarations

`ConsentTexts.DeclaredText(text)` gives the words for a purpose, data category or region as a declaration states it, and
`CookiePolicyTable` and the notice sections show those. The declarations that the packages of this repository register have a text in both
languages under a `Declaration.<...>` key: `Declaration.Purpose.<Feature>`, `Declaration.Cookie.<Cookie>`, `Declaration.Data.<Category>`
and `Declaration.Region.<Region>`; `Resources/ConsentTexts.resx` lists them. Replace one by its key, as above. Supply the
texts of your own declarations by the words you declared:

```csharp
var texts = ConsentTexts.For(CultureInfo.GetCultureInfo("pt-BR"), declaredTexts: new Dictionary<string, string>
{
    ["Delivers the pages the visitor asks for."] = "Entrega as páginas que o visitante pede.",
});
```

A text without an entry is shown as declared, and a blank one throws `ArgumentException`. The language never changes
`PrivacyCatalog.Version`, which hashes the text as declared.

The components write no `lang` attribute: set it on the page, and on the component when
`Texts` is in another language than the page.

### Styling

`consent.css` is a static web asset (`_content/PandaBear.SharedKernel.Blazor.Consent/consent.css`). Every colour is a custom property:
`--consent-color-surface`, `-text`, `-muted`, `-border`, `-action`, `-action-hover`, `-on-action` and `-focus`, plus `--consent-font`,
`--consent-radius` and `--consent-space`. Each falls back to the matching `--site-*` token of
`PandaBear.SharedKernel.Blazor.Site`, then to a default whose text pairs reach 4.5:1 and whose focus ring reaches 3:1 in the light and the
dark scheme (a test measures them). Override a token with `light-dark()` to keep both schemes. Controls are at least 2.75rem high.

## Google tag

`<GoogleTag Nonce="..." />`, registered with `services.AddGoogleTag(...)`, follows
[Consent Mode v2](https://developers.google.com/tag-platform/security/guides/consent). On every page it writes, before anything else:

```js
window.dataLayer=window.dataLayer||[];function gtag(){dataLayer.push(arguments);}
gtag('consent','default',{'ad_storage':'denied','analytics_storage':'denied','ad_user_data':'denied','ad_personalization':'denied','wait_for_update':500});
```

Only when a signal is granted does it then write `gtag('consent','update',{...})` with the granted signals, `gtag('js',new Date())`,
`gtag('config','<id>')` and a `<script async src="https://www.googletagmanager.com/gtag/js?id=<id>">` element. Without consent no
Google script is requested. The update is written by the server on the page after the visitor's choice, since the choice is a form post
and a redirect.

| `GoogleTagOptions` | Default | Meaning |
| --- | --- | --- |
| `MeasurementId` | none | `G-`, `GT-` or `AW-` and 4 to 20 upper-case letters or digits. Without it the component renders nothing and declares nothing. |
| `WaitForUpdate` | 500 ms | `wait_for_update`, at most ten seconds. |
| `AdvertisingSignals` | `false` | Marketing consent also grants `ad_storage`, `ad_user_data` and `ad_personalization`, and the catalog declares them as Marketing. |
| `RegionDefaults` | empty | `GoogleRegionDefault(regions, granted)` for ISO 3166 codes such as `US` or `US-CA`; written after the global default. Default: denied everywhere. |

Analytics consent grants `analytics_storage`. With `AdvertisingSignals` off, Marketing consent grants nothing to Google, so it loads
nothing for it: `gtag.js` is requested only when a signal is granted, so Marketing alone loads it only with `AdvertisingSignals` on.

### Consent mode

Basic is the only mode shipped: no Google script is requested until a signal is granted, so no ping is sent while consent is denied.
Advanced mode (tags loaded before consent, cookieless pings) is not offered; the reasons, the measurement trade-off and what an
operator who adds it must put in the privacy notice are in [Privacy and consent](../../../docs/privacy-and-consent.md#google-tag-basic-consent-mode-only).

## Meta Pixel

`<MetaPixel Nonce="..." EventId="..." />`, registered with `services.AddMetaPixel(...)`, follows Meta's
[consent guidance](https://developers.facebook.com/docs/meta-pixel/implementation/gdpr). On every page it writes the `fbq` queue stub,
`fbq('consent','revoke');` and `fbq('init','<id>');`. Only after Marketing consent does it write `fbq('consent','grant');`,
`fbq('track','PageView');` and the `<script async src="https://connect.facebook.net/en_US/fbevents.js">` element. `EventId`
(letters, digits and `_ . : -`, at most 64) is passed as `eventID` to the page view, `fbq('track','PageView',{},{eventID:'<id>'})`, so
Meta can deduplicate it against the same event sent through the Conversions API. `MetaPixelOptions.PixelId` is 5 to 20 digits; without
it the component renders nothing and declares nothing.

The package loads `fbevents.js` only with consent, which is stricter than Meta's minimum (revoked consent with the script loaded): the
visitor's IP address does not reach Meta before the choice.

## Privacy declarations

Each tag registers a `ProcessingDeclaration` with `AddProcessingDeclaration`, only when it is active, so the banner, the policy table
and the consent cookie follow what the application really does. Processors are declared as outside the EU and Brazil.

| Tag | Category | Cookies declared | Processor |
| --- | --- | --- | --- |
| Google Analytics | Analytics | `_ga`, `_ga_*` (400 days, the longest a browser keeps a cookie; Google documents two years) | Google LLC |
| Google ads signals (`AdvertisingSignals`) | Marketing | `_gcl_au` (90 days) | Google LLC |
| Meta Pixel | Marketing | `_fbp`, `_fbc` (90 days) | Meta Platforms, Inc. |

These are the cookies the vendors document at the time of writing. Check them against the vendors' current documentation, and against
the cookies the browser actually holds, before relying on them: the declarations are what the visitor is told. These cookies are set by
the vendors' scripts in the browser, so the server-side cookie audit of `AspNetCore.Consent` does not see them.

## Security: third-party code and its risk

This package makes the visitor's browser load, with consent, code that this repository does not control:

| Loaded from | When | Fixed address |
| --- | --- | --- |
| Google | Analytics consent (or Marketing with `AdvertisingSignals`) | `https://www.googletagmanager.com/gtag/js?id=<id>` |
| Meta | Marketing consent | `https://connect.facebook.net/en_US/fbevents.js` |

Treat both as a supply-chain and privacy risk to review: each can change its code at any time, sets identifiers, can load further
scripts, and sends visitor data to a processor outside the EU and Brazil, which needs a lawful basis (consent) and may need a data
transfer mechanism that this package does not provide. The application decides whether to use them.

Defences that the package keeps:

- The script addresses are constants. Only the id is added to the Google address, after it matched a strict pattern.
- Every value written into a script is validated with an anchored pattern (`\z`, so a trailing line break fails too) before it is
  written: the measurement id, the pixel id, the event id, the region codes and the nonce. `AddGoogleTag` and `AddMetaPixel` refuse an
  invalid setting with `ArgumentException`, and a component refuses one that was set later with `InvalidOperationException`. No
  message repeats the offending value, and nothing is built from a request.
- The inline scripts carry the nonce that the host passes, so a Content Security Policy with `script-src 'nonce-...'` can allow them.
  The tag scripts have the nonce too, and a strict policy must also allow the vendors' hosts, which
  [`TagContentSecurityPolicy`](#content-security-policy) lists. The Meta stub creates no script element dynamically, so
  `strict-dynamic` is not needed.

### Content Security Policy

`TagContentSecurityPolicy`, registered by `AddGoogleTag` and `AddMetaPixel`, lists the sources that the active tags need, so turning a
tag on by configuration does not mean editing the policy by hand. Every list is empty when no tag has an id. The sources do not depend
on the visitor's consent: the policy is the same for every request, and the tags decide per request what to load.

| Active | `ScriptSources` | `ImageSources` | `ConnectSources` | `FrameSources` |
| --- | --- | --- | --- | --- |
| Google tag | `https://www.googletagmanager.com` | `https://www.googletagmanager.com` `https://*.google-analytics.com` | `https://www.googletagmanager.com` `https://*.google-analytics.com` `https://*.google.com` | none |
| Google tag with `AdvertisingSignals` | `https://www.googletagmanager.com` | the above and `https://*.google.com` `https://*.g.doubleclick.net` | the above and `https://*.g.doubleclick.net` `https://pagead2.googlesyndication.com` | `https://www.googletagmanager.com` |
| Meta Pixel | `https://connect.facebook.net` | `https://www.facebook.com` | `https://www.facebook.com` | none |

With both tags active each list holds the Google sources first, then Meta's, and none twice.

Compose it with `UseSecurityHeaders` and the `{nonce}` placeholder of `PandaBear.SharedKernel.AspNetCore`:

```csharp
builder.Services.AddCspNonce();
var app = builder.Build();

var tags = app.Services.GetRequiredService<TagContentSecurityPolicy>();
app.UseSecurityHeaders(string.Join("; ",
    "default-src 'self'",
    $"script-src 'self' 'nonce-{{nonce}}' {string.Join(' ', tags.ScriptSources)}",
    $"img-src 'self' {string.Join(' ', tags.ImageSources)}",
    $"connect-src 'self' {string.Join(' ', tags.ConnectSources)}",
    $"frame-src 'self' {string.Join(' ', tags.FrameSources)}"));
```

```razor
@inject ICspNonce CspNonce

<GoogleTag Nonce="@CspNonce.Value" />
<MetaPixel Nonce="@CspNonce.Value" />
```

A policy with a nonce makes the response private: the nonce belongs to one request, so `UseDefaultPublicCaching` does not mark such a
response `public`, and `UseSecurityHeaders` turns a `public` or `s-maxage` that is already there into `private`. No page of the site
is then kept by a shared cache, whatever the visitor's consent.

Where the values come from:

- **Google.** Google's [Content Security Policy guide](https://developers.google.com/tag-platform/security/guides/csp), section
  "Google Analytics": the list "without any Ads features", or the full list with `AdvertisingSignals`. The guide names the script
  directive `script-src-elem`; the same source works in `script-src`. The full list also has `https://*.google.<TLD>`, Google's
  country domains, which one source cannot express, so it is left out. An operator who sees blocked requests to a country domain,
  such as `https://www.google.pt`, adds that domain to `img-src` and `connect-src`.
- **Meta.** Meta's [advanced Pixel documentation](https://developers.facebook.com/docs/meta-pixel/advanced/) says to allow
  JavaScript from `https://connect.facebook.net`, and names no other host. `https://www.facebook.com` is the address the pixel sends
  its events to (`https://www.facebook.com/tr`); Meta's Content Security Policy text does not list it, so check it against the
  requests the browser makes.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Blazor.Consent`. C# namespace: `SharedKernel.Blazor.Consent`. Assembly/project identity:
`SharedKernel.Blazor.Consent`. It depends on the ASP.NET Core shared framework, `PandaBear.SharedKernel.Privacy` and
`PandaBear.SharedKernel.AspNetCore.Consent`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private
feed. This README does not imply availability on nuget.org.
