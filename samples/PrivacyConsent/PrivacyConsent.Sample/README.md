# Privacy and consent sample

A minimal ASP.NET Core site that wires the privacy catalog end to end. Read [Privacy and consent](../../../docs/privacy-and-consent.md)
first.

- `AddConsent`, `UseConsent` and `MapConsent` ask for consent only for what the catalog says needs it, and keep undeclared cookies off the
  response. The home page shows a plain HTML banner form only while `IConsentAccessor` says a decision is needed.
- `AddPageViews(...).AddUmami()` adds cookieless analytics only when `ConnectionStrings:umami` is set. It is off by default, so the catalog
  lists no web analytics.
- `AddCultureChoiceCookie()` declares the language-choice cookie, a strictly necessary session cookie set only on an explicit switch, so it
  needs no consent and does not show the banner by itself.
- A stub `ProcessingDeclaration` for a third-party analytics processor (category `Analytics`, no cookie, never called) is what makes the
  catalog need consent and the banner show. Remove it and the site needs no banner at all.
- `AddOperatorProfile` reads the invented operator of `appsettings.json`, and `/privacy` renders its privacy notice with the Blazor
  components, above the form that withdraws consent. Remove a section such as `DataProtectionOfficer` and its heading disappears; remove a
  required value such as `LegalName`, or the `LegalBases` entry of an active feature, and the site does not start outside Development. The
  page follows the browser's language, English or Brazilian Portuguese; `/privacy?culture=pt-BR` shows the operator's texts of `Localized`.
- `/cookie-policy` renders the catalog as plain HTML: features, purposes, processors, data sent and every cookie.

Run it with `dotnet run --project samples/PrivacyConsent/PrivacyConsent.Sample -c Release`, then open `/`, `/cookie-policy` and `/privacy`. To turn the
analytics on, set `ConnectionStrings__umami` to `Endpoint=<Umami base address>;WebsiteId=<website id>`; the policy page then lists "Web
analytics" as a feature that needs no consent but is named in the notice.

The conversion events are not part of the sample.
