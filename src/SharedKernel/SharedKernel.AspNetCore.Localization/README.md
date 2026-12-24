# SharedKernel.AspNetCore.Localization

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Path-prefix localization for ASP.NET Core sites whose URLs start with the culture (`/pt/tours`, `/en/tours`). The consuming
application owns the list of languages, the excluded routes, and the translated content; this package supplies the
mechanics. It builds on the `SupportedCultures` and `ContentCulture` value objects of
`PandaBear.SharedKernel.BuildingBlocks`.

## What is inside

- `PathCultureRequestCultureProvider`: a `RequestCultureProvider` that reads the first path segment against a
  `SupportedCultures` set, for `UseRequestLocalization`. Like `CulturePath.TryParse`, it accepts only the exact canonical
  segment (`/en/tours`, not `/EN/tours`). The request culture is the segment, or, when the provider is created with
  `CultureLanguageTags`, the language tag the segment's culture declares (`/pt/tours` gives `pt-BR`). See
  [Language tags other than the segment](#language-tags-other-than-the-segment).
- `UsePathRequestLocalization`: request localization whose only source is the culture segment of the path, with
  `PathCultureRequestCultureProvider`. It takes `CultureLanguageTags` (the request runs as the tag the segment's culture declares) or
  `SupportedCultures` (it runs as the segment). Any other path runs as the default, the response names the language in
  `Content-Language`, and neither `Accept-Language`, a query string nor a cookie changes it, so a page's address alone decides its
  language.
- `UseCulturePathRedirect`: redirects GET and HEAD requests without a supported prefix (`/`, `/tours`, `/fr/tours`) to the
  same local path under the best culture, with a 302. The culture is the remembered-choice cookie, then the Accept-Language
  header by quality, then the default culture. The response carries `Vary: Accept-Language, Cookie`. A first segment that
  names a supported culture in another form, a spelling (`/EN/tours`, `/%20en/tours`) or a regional name that
  `SupportedCultures.Resolve` maps to it (`/pt-BR/tours` when `pt` is supported), gets a 301 to the canonical segment
  (`/pt/tours`) with the rest of the path and the query kept, so each page has exactly one URL; a bare segment (`/pt-BR`) goes to `/pt/`, the canonical home. The target is only ever
  the path base, a supported culture, and the original local path and query, so it cannot leave the site. Paths under an
  excluded prefix (for example `/api`) pass through. Register it after static files.
- File paths: a path whose last segment contains a `.` (`/robots.txt`, `/css/site.css`, `/en/brochure.pdf`) is treated as a
  file and passes through without localization or redirect. `Slug` never contains `.`, so content paths built from slugs
  are always localized; do not end a localized route with a segment that contains `.`.
- `RememberCulture`: writes the remembered-choice cookie (HTTP-only, SameSite=Lax, session) from the endpoint of the visitor's explicit language switch.
  See [The remembered-choice cookie](#the-remembered-choice-cookie).
- `CultureChoice`: `MapCultureChoice` maps the endpoint of the explicit language switch, which calls `RememberCulture`. `AddressOrHome`
  gives the address that a form posts to for the page of the current request, and `Address` for a page the application knows. See [The language switch](#the-language-switch).
- `CulturePath`: `TryParse`, `Prepend`, and `Switch` read, add, or swap the culture segment, for example to build
  language-switcher links.

## The remembered-choice cookie

`RememberCulture` stores only the culture name. Its path is the request's path base (`/` when empty), so a site hosted under
`/app` does not set a cookie for the whole host. `Secure` follows `Request.IsHttps`: behind a proxy or load balancer that
terminates TLS, configure forwarded headers (`UseForwardedHeaders` with `X-Forwarded-Proto`) before it runs, or the cookie is
sent without `Secure`. The cookie is a session cookie: it has neither `Max-Age` nor `Expires`, so the browser drops it when the session ends.
Call `RememberCulture` only when the visitor explicitly switches language, never to record an inferred culture. Under WP29
Opinion 04/2012 (WP194) section 3.6, a language preference cookie is exempt from consent only when the visitor asked for it and
only for a session or a short time, so it is strictly necessary. It is marked `IsEssential = true`, so a cookie-consent policy
(`CookiePolicyOptions.CheckConsentNeeded`) does not suppress it. A longer-lived choice would need consent or a visible notice
at the switch.

### The language switch

`MapCultureChoice` maps `POST /language/{culture}?page=...`. It is the only endpoint of the package that sets the cookie, and it works
without a script:

```csharp
builder.Services.AddCultureChoiceCookie();

app.UseCulturePathRedirect(supported, excludedPrefixes: [new PathString(CultureChoice.DefaultPrefix)]);
app.MapCultureChoice(supported);

// For the button that chooses English on the page of the current request, such as /pt/tours?page=2
var page = request.Path.ToUriComponent() + request.QueryString.ToUriComponent();
var address = CultureChoice.AddressOrHome(en, page); // /language/en?page=%2Fpt%2Ftours%3Fpage%3D2
```

The visitor controls the path and query of a request, and a server accepts some that are not a URL-escaped local address, such as a query
with a raw control character or a path that starts with `//`. `AddressOrHome` then gives the address that leads to the home page of the
chosen culture. `Address` throws an `ArgumentException` for such a page, so use it only for a page that the application itself names.

`LanguageSwitcher` of `PandaBear.SharedKernel.Blazor.Site` renders the form with `PostsChoice` and one such address per language. Under a
path base, put `Request.PathBase` in front of the address.

| Request | Answer |
| --- | --- |
| From a page of the site | 302 to the same page in the chosen culture, query kept, with the cookie |
| Posted by another site | 400, no cookie |
| A culture that is not supported | 404, no cookie |
| `page` missing, not URL-escaped, or not a local address (`https://...`, `//...`) | 302 to the home page of the chosen culture, with the cookie |
| GET | 405, no cookie |

The cross-site check is the framework's `ICsrfProtection`: `Sec-Fetch-Site`, else `Origin`. It needs no token, so a page with the switch
sets no antiforgery cookie and stays in shared caches. A client that sends neither header is not a browser and is let through; it can only
set its own cookie. Answers carry `Cache-Control: no-store`.

### Declaring the cookie in the privacy catalog

`services.AddCultureChoiceCookie(cookieName = "culture-choice")` declares the cookie in the application's `PrivacyCatalog`
(`PandaBear.SharedKernel.Privacy`) as a **strictly necessary**, first-party session cookie that needs no consent, and does nothing else. Call it only when
the site has a language switch that calls `RememberCulture`; a site without one sets no cookie and declares nothing. The package
references only the privacy package, never the consent package.

The decision is made: the cookie is strictly necessary and a session cookie, for the WP194 section 3.6 reasons above, so the
declaration and `IsEssential` agree and the cookie alone never makes a site need a consent banner.

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version.

```text
dotnet add package PandaBear.SharedKernel.AspNetCore.Localization --version <validated-candidate-version> --source <private-candidate-feed>
```

```csharp
using Microsoft.AspNetCore.Localization;
using SharedKernel.AspNetCore.Localization;
using SharedKernel.BuildingBlocks;

var supported = SupportedCultures.Create(
    ContentCulture.Restore("pt"),
    [ContentCulture.Restore("pt"), ContentCulture.Restore("en")]).Value;

var app = WebApplication.CreateBuilder(args).Build();
app.UseStaticFiles();
app.UseCulturePathRedirect(supported, excludedPrefixes: [new PathString("/api")]);
app.UseRequestLocalization(options =>
{
    options.RequestCultureProviders.Insert(0, new PathCultureRequestCultureProvider(supported));
});

// In a language switcher: the same page under another culture.
var switchPath = CulturePath.Switch(new PathString("/pt/tours/42"), ContentCulture.Restore("en"), supported); // /en/tours/42
```

## Language tags other than the segment

A site can keep short addresses and content keys (`/pt/...`, stored under `pt`) while its pages declare a regional language
(`pt-BR`) in `<html lang>`, `Content-Language`, `hreflang`, and `og:locale`, and format numbers and dates with it. Describe the
mapping once with `CultureLanguageTags` from `PandaBear.SharedKernel.BuildingBlocks` and pass it to the provider. Only the
cultures that declare another tag are listed; the others declare themselves, so without a mapping the behavior is the same as
the `SupportedCultures` constructor. `CultureLanguageTags.Create` rejects a culture that is not supported, a culture with two
tags, and a tag that two cultures would declare, so `.Value` stops the application at start-up with that message.

`UsePathRequestLocalization(languageTags)` sets this up. To register the provider by hand, register the tags, not the segments,
as the supported cultures and UI cultures: the middleware accepts only a provider result it
supports, and would otherwise fall back to a parent (`pt`) or the default. The address segment stays the culture:
`/pt-BR/tours` is not a localized address, and `CulturePath`, `UseCulturePathRedirect`, and `RememberCulture` keep working with
the `SupportedCultures` set. The redirect matches `Accept-Language` against the segments with `SupportedCultures.Resolve`, so a
tag that refines its segment's language (`pt-BR` for `pt`) is matched through its parent.

```csharp
var pt = ContentCulture.Restore("pt");
var en = ContentCulture.Restore("en");
var supported = SupportedCultures.Create(pt, [pt, en]).Value;
var languageTags = CultureLanguageTags.Create(supported, [new CultureLanguageTag(pt, ContentCulture.Restore("pt-BR"))]).Value;
app.UsePathRequestLocalization(languageTags); // pt-BR for /pt/..., en for /en/...

// A page under /pt/ runs as pt-BR. Build its links from the culture, and declare the tag:
var page = languageTags.TryGetCulture(CultureInfo.CurrentUICulture.Name, out var culture) ? culture : supported.Default; // pt
var english = CulturePath.Switch(new PathString("/pt/tours/42"), en, supported);                                         // /en/tours/42
var hreflang = languageTags.LanguageTagOf(en).Value;                                                                     // en
```

The head and link helpers take the language tag to declare, not the segment: `AlternateLink`, `LanguageLink`, and
`PageHead.Locale` in `PandaBear.SharedKernel.Blazor.Site`, and `SitemapAlternate` in `PandaBear.SharedKernel.AspNetCore.Seo`.
Pass `languageTags.LanguageTagOf(culture)`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.AspNetCore.Localization`. C# namespace: `SharedKernel.AspNetCore.Localization`. Assembly/project
identity: `SharedKernel.AspNetCore.Localization`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured
local/private feed. This README does not imply availability on nuget.org.
