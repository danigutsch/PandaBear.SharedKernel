# Privacy and consent

This is engineering documentation, not legal advice. It describes what the code does and the decisions it leaves to the operator. Whether
a site needs a banner, which category a cookie belongs to, and what a privacy notice must say depend on the operator's jurisdiction and
facts, and need a lawyer's reading.

A feature that stores something in the visitor's browser or sends data to a processor states it in one place, the
`ProcessingDeclaration`. Everything that has to agree about what the application does derives from those statements, so a banner, a
consent record, a cookie audit and a policy page cannot disagree with the code.

## The declaration model

The package [`SharedKernel.Privacy`](../src/SharedKernel/SharedKernel.Privacy/README.md) has no ASP.NET reference.

| Type | Declares |
| --- | --- |
| `ProcessingDeclaration` | One purpose of one feature: category, cookies, other browser storage keys, a `DataFlowDeclaration`, `RequiresConsent`. |
| `CookieDeclaration` | A cookie name, or a name prefix for a family, with purpose, lifetime (`null` for a session cookie), category and first-party flag. |
| `ProcessorDeclaration` | Who receives data: name, country or region, self-hosted flag, privacy notice link. |
| `ConsentCategory` | `StrictlyNecessary`, `Functional`, `Analytics`, `Marketing`. |
| `PrivacyCatalog` | The immutable aggregate of every registered declaration. |

`RequiresConsent` is `true` for every category except `StrictlyNecessary`. A declaration may set it to `false` only when it stores
nothing in the browser and its processor is self-hosted; any other combination throws.

### A feature declares itself only when it is active

A feature registers its declaration from the same `AddX()` extension that turns it on, and only on the path where it is on:

```csharp
public static IServiceCollection AddMyFeature(this IServiceCollection services)
{
    services.AddMyFeatureServices();
    return services.AddProcessingDeclaration(new ProcessingDeclaration(
        feature: "My feature",
        purpose: "Remembers the theme the visitor chose.",
        category: ConsentCategory.Functional,
        cookies: [new CookieDeclaration("theme", "Remembers the chosen theme.", ConsentCategory.Functional, lifetime: TimeSpan.FromDays(365))]));
}
```

A feature that is not added registers nothing, so the catalog never lists a cookie that the application cannot set, and never omits one
that it can. Features of this repository that declare themselves:

| Feature | Registered by | Declares |
| --- | --- | --- |
| Consent | `AddConsent` | The consent cookie and the antiforgery cookie family, both strictly necessary. |
| Localization | `AddCultureChoiceCookie` | The culture-choice cookie, strictly necessary, session. Only the endpoint of `MapCultureChoice` sets it, on an explicit language switch. |
| Web analytics | `AddUmami`, only when `ConnectionStrings:umami` is present | Cookieless, self-hosted page views. `RequiresConsent` follows `UmamiPageViewTargetOptions.RequireConsent` (off by default); `Retention` states how long the rows are kept. |
| Authentication | `AddAntiforgeryProtectedSignOut` | The antiforgery cookie family. |
| Authentication.Bff | `AddUserTokenManagement` | The session, correlation and nonce cookies. |
| Google tag | `AddGoogleTag`, only when configured | Google Analytics cookies, plus the advertising cookie when `AdvertisingSignals` is on. |
| Meta Pixel | `AddMetaPixel`, only when configured | The Meta browser cookies, marketing. |
| GA4 conversions | `AddConversions().AddGa4`, only when `ConnectionStrings:ga4` is present | Server-side events to Google, consent gated. `Region=EU` in the connection string collects in the EU; hashed e-mail and phone go only with Marketing consent. |
| Meta conversions | `AddConversions().AddMeta`, only when `ConnectionStrings:meta` is present | Server-side events to Meta, marketing, consent gated. |

The banner, preferences and policy table are in [`SharedKernel.Blazor.Consent`](../src/SharedKernel/SharedKernel.Blazor.Consent/README.md).
The conversion targets are in [`SharedKernel.AspNetCore.Conversions`](../src/SharedKernel/SharedKernel.AspNetCore.Conversions/README.md).

Two declarations may not claim the same cookie name or overlapping prefixes. The catalog throws and names both features, so a collision
stops the host instead of producing two policies.

## What derives from the catalog

| Output | Derived from the catalog |
| --- | --- |
| Banner | `IConsentAccessor.GetState(context).IsDecisionNeeded` is `false` when no declaration requires consent, so a site whose features need none shows no banner. The banner markup is the application's. |
| Consent cookie | `{catalog version}.{category mask}.{decided at}`, followed by `.{record id}` when a consent record store is registered. `PrivacyCatalog.Version` is a hash of every declaration, purpose text as declared included and translations left out, so adding a feature or changing a declaration makes a stored consent stale and asks again. |
| Cookie audit | `UseConsent` checks every `Set-Cookie` before the response leaves. An undeclared cookie throws in Development and Testing and is counted and logged by name elsewhere. A cookie whose category was not granted is removed. |
| Policy page | `CookiePolicyTable` renders the cookies and processors; the sample also renders `PrivacyCatalog.Declarations` as plain HTML. |
| Privacy notice | `PrivacyNotice` renders the declarations together with the operator profile (below). |
| Caching | A component that renders by consent state calls `HttpContext.VaryByConsent()`, which adds `Vary: Cookie, Sec-GPC, DNT` when the catalog needs consent, so `UseDefaultPublicCaching` never marks such a page `public`. Markup of the application that reads `IConsentAccessor` calls it too. |
| Content Security Policy | `TagContentSecurityPolicy` lists the sources that the active Google and Meta tags need, for the application to compose its policy when it starts. |
| Tests | `PrivacyAssertions` and `PrivacyCatalogSnapshot` (below). |

The details, endpoints, options and telemetry are in the [consent package README](../src/SharedKernel/SharedKernel.AspNetCore.Consent/README.md).
A decision that denies a category also expires the matching cookies the browser sent with the request; a cookie that a third-party script set on a parent domain cannot be removed from the server.

## The operator profile and the privacy notice

A privacy notice also states facts that no feature knows: who the controller is, whether there is a data protection officer, which
authority takes complaints. They differ between operators, and laws make some of them conditional on the operator's size, activity or
place, so they are settings of the deployment. `builder.AddOperatorProfile()` reads and checks them, and the
[`PrivacyNotice`](../src/SharedKernel/SharedKernel.Blazor.Consent/README.md#privacynotice) component renders them with the catalog.

The code decides no condition. The operator answers each one by setting or leaving out a section, and a section left out has no heading in
the notice.

```json
{
  "OperatorProfile": {
    "LegalName": "Example Tours Ltd",
    "PostalAddress": "1 Example Street\n12345 Exampletown",
    "Email": "privacy@tours.example",
    "Identification": [
      { "Label": "Company number", "Value": "12345678" },
      { "Label": "Share capital", "Value": "10,000" }
    ],
    "Regions": [ "Northland" ],
    "Regimes": [ "Gdpr", "Lgpd" ],
    "DataProtectionOfficer": {
      "Name": "Example Officer",
      "Email": "officer@tours.example"
    },
    "Representative": {
      "Name": "Example Representative Ltd",
      "PostalAddress": "2 Example Street, Exampletown",
      "Email": "representative@tours.example"
    },
    "SupervisoryAuthorities": [
      { "Name": "Example Authority", "ComplaintAddress": "https://authority.example/complaints", "Region": "Northland" }
    ],
    "LegalBases": [
      { "Feature": "Antiforgery", "Basis": "LegitimateInterests", "Interest": "Keeping forms safe from abuse" },
      { "Feature": "Consent", "Basis": "LegalObligation" },
      { "Feature": "Localization", "Basis": "Contract" },
      { "Feature": "Web analytics", "Basis": "LegitimateInterests", "Interest": "Knowing which pages are read" }
    ],
    "ServerLogRetention": "30.00:00:00",
    "Retention": [
      { "Label": "Booking requests", "Period": "365.00:00:00" }
    ],
    "Transfers": [
      { "Processor": "Example Analytics", "Safeguard": "StandardContractualClauses", "CopyAddress": "https://tours.example/clauses" }
    ],
    "Localized": {
      "pt": {
        "PostalAddress": "Rua Exemplo 1\n12345 Exampletown",
        "Identification": [
          { "Label": "Número da empresa" },
          { "Label": "Capital social", "Value": "10.000" }
        ],
        "LegalBases": [
          { "Interest": "Proteger os formulários contra abuso" },
          {},
          {},
          { "Interest": "Saber quais páginas são lidas" }
        ],
        "Retention": [
          { "Label": "Pedidos de reserva" }
        ]
      }
    }
  }
}
```

Every key is below `OperatorProfile`. "Required" values stop the host at start when they are missing outside Development; in Development
the notice shows a marker in their place. Invalid values stop the host everywhere. Messages name the setting and never repeat its value.

| Setting | Required | What it answers | Source |
| --- | --- | --- | --- |
| `LegalName`, `PostalAddress`, `Email` | yes | Who the controller is and how to reach it. `Email` is also the channel for the rights. | GDPR Art. 13(1)(a); LGPD Art. 9, III and IV |
| `Identification` (`Label`, `Value`) | no; both parts when a line is present | Company details that other laws of the operator's place ask a site to show, such as a tax number, a registry entry or the share capital. Shown in order in the notice, and on their own, for example in a footer, by `OperatorIdentification`. | outside these texts |
| `DataProtectionOfficer` (`Name`, `Email`) | no; `Email` when the section is present | The officer, when the operator has one. GDPR Art. 37 lists when an officer is designated. LGPD Art. 41 has the controller name one and publish the officer's identity and contact; Resolução CD/ANPD nº 2/2022 Art. 11 exempts small agents, which then keep a contact channel (`Email` of the profile). | GDPR Art. 13(1)(b), Art. 37; LGPD Art. 41; Resolução CD/ANPD nº 2/2022 Art. 11 |
| `Representative` (`Name`, `PostalAddress`, `Email`) | no; all when the section is present | The representative of an operator that is not established in the Union and that the GDPR still covers. | GDPR Art. 13(1)(a), Art. 27 |
| `Regions` | yes | Where a processor is no transfer. Spell each region as the `ProcessorDeclaration.Region` of the declarations; case does not matter. | GDPR Art. 13(1)(f); LGPD Art. 33 |
| `Transfers` (`Processor` or `Region`, `Safeguard`, `CopyAddress`) | an entry for each declared processor outside `Regions` that is not self-hosted | The safeguard of a transfer, `AdequacyDecision`, `StandardContractualClauses` or `Consent`, and where to obtain a copy. `Processor` is spelled as the `ProcessorDeclaration.Recipient`, such as `Google LLC`, and one entry covers every declaration of that recipient. An entry that names the `ProcessorDeclaration.Name` of one declaration wins over it, and both win over one that names the region. An entry that matches no declaration is shown too. | GDPR Art. 13(1)(f); LGPD Art. 33 |
| `Regimes` | yes, at least one | Which lists of rights appear: `Gdpr` (Art. 15 to 22), `Lgpd` (Art. 18). | GDPR Art. 13(2)(b); LGPD Art. 9, VII, Art. 18 |
| `SupervisoryAuthorities` (`Name`, `ComplaintAddress`, `Region`) | yes, at least one with `Name` and `ComplaintAddress` | Who takes complaints. `ComplaintAddress` is an absolute `https` address; `Region` is an optional label. | GDPR Art. 13(2)(d); LGPD Art. 18, paragraph 1 |
| `LegalBases` (`Feature`, `Basis`, `Interest`) | an entry for each active feature with a declaration that needs no consent; `Interest` when the basis is `LegitimateInterests` | The legal basis of that processing: `LegitimateInterests`, `Contract` or `LegalObligation`, and the interest pursued. `Feature` is spelled as `ProcessingDeclaration.Feature`; case does not matter. Processing that needs consent has consent as its basis and takes no setting. An entry for a feature that is not active has no effect. | GDPR Art. 13(1)(c) and (d) |
| `ServerLogRetention` | no | How long server logs are kept, as a [period](#periods). Without it the notice has no line about server logs. | GDPR Art. 13(2)(a); LGPD Art. 9, II |
| `Retention` (`Label`, `Period`) | no; both parts when an entry is present | How long other data is kept that no declaration covers. `Period` is a [period](#periods). | GDPR Art. 13(2)(a); LGPD Art. 9, II |

`AddConsent` declares the features `Consent` and `Antiforgery`, and `AddCultureChoiceCookie` declares `Localization`. All three need no
consent, so each needs a `LegalBases` entry while it is active. The code states no basis for them; which one applies is the operator's decision.

### Periods

A period is a `RetentionPeriod`, in settings and in declarations, and a page shows it in the unit it is stated in:

| Setting | Code | Shown in English | Shown in Brazilian Portuguese |
| --- | --- | --- | --- |
| `30.00:00:00` | `TimeSpan.FromDays(30)` | 30 days | 30 dias |
| `P13M` | `RetentionPeriod.FromMonths(13)` | 13 months | 13 meses |
| `P5Y` or `P60M` | `RetentionPeriod.FromYears(5)` | 5 years | 5 anos |

Months and years are calendar units and have no exact length, so code that deletes data subtracts `RetentionPeriod.Months` from a date
instead of converting them to days. Cookie lifetimes stay a `TimeSpan`, because a browser counts them in seconds.

A retention in days has the same catalog version whether it is written as a `TimeSpan` or a `RetentionPeriod`. Restating a declared
retention in another unit, such as 13 months for 396 days, changes the declaration and its version, so every visitor is asked again. The periods of the
operator profile are not part of the version.

### Texts per culture

`Localized:<culture>` repeats the keys of the profile whose texts differ in that culture, such as `pt-BR` or `pt`. Each text is looked up
in the culture, then in its parent (`pt-BR`, then `pt`), then in the profile itself, so an override holds only what differs and the
profile is valid without any. The components use `CultureInfo.CurrentUICulture`.

- These keys can differ: `PostalAddress`, `Representative:PostalAddress`, `Identification:<n>:Label` and `Value`,
  `SupervisoryAuthorities:<n>:Name`, `ComplaintAddress` and `Region`, `LegalBases:<n>:Interest`, `Retention:<n>:Label`, and
  `Transfers:<n>:CopyAddress`. Any other key stops the host in every environment.
- `<n>` is the position in the profile's list. An override of an entry that the profile does not have stops the host, as does a section
  that is not named after a culture. Addresses are checked as in the profile.
- A blank override counts as not set and falls back.

### What the notice leaves to the application

- **Processing that no feature declares**, such as delivering pages, bookings or a hosting provider. Register a `ProcessingDeclaration`
  for it and the notice lists it.
- **Whether the visitor has to provide data, and automated decisions** (GDPR Art. 13(2)(e) and (f)).
- **Translations of its own declarations.** See [Texts of declarations](#texts-of-declarations).

### Texts of declarations

A declaration states its purposes, data categories and processor regions once, in English. Those words are what `PrivacyCatalog.Version`
hashes and what the operator profile matches a region against, so neither depends on the language of a page. The components look the words
up when they render, with `ConsentTexts.DeclaredText`:

1. the text that the application supplies for the declared words, `ConsentTexts.For(culture, declaredTexts: ...)`;
2. the shipped text, for the declarations that packages of this repository register: a `Declaration.<...>` entry in both resource files,
   found by its English words and replaceable by its key like every other text;
3. the words as declared.

An application translates its own declarations with the first step and passes the result as `Texts`. Words that a shipped declaration also
uses, such as `page address`, need no entry.

A declaration whose processor is a third party that another package also declares names it the same way in `ProcessorDeclaration.Recipient`,
with the same privacy notice address; a test fails while two built-in declarations name one recipient differently. Pages show the
recipient. The catalog version covers `Name` and `Region`, not `Recipient`.

To add a declaration to a package of this repository, add its words to `ConsentTexts.resx` exactly as declared and their translation to
`ConsentTexts.pt-BR.resx`, and register the feature in `ConsentSite.WithEveryBuiltInFeature` of the component tests; a test fails while a
text is missing. Changing the English words of a declaration changes the version and asks every visitor again; changing a translation does not.

To add a regime to the package, add a `PrivacyRegime` value, its list of rights in `NoticeKeys` and the texts in both resource files; a
test fails while one is missing. No existing member changes.

## Cookieless versus consent

Choose per feature, and record the choice in the declaration.

- **The feature stores nothing in the browser and the processor is self-hosted.** Server-side Umami page views of
  [`SharedKernel.AspNetCore.WebAnalytics`](../src/SharedKernel/SharedKernel.AspNetCore.WebAnalytics/README.md) are this case. The
  declaration sets `RequiresConsent` to `false`, so the catalog needs no banner for it. Whether the law accepts that reading for a given
  site is the operator's decision.
- **It still has to be named in the privacy notice.** No banner is not no disclosure. The address shortened to its network and the
  `User-Agent` are personal data in transit, so the notice must name the self-hosted analytics, what it collects, why, that no cookie is
  set, that `Sec-GPC` and `DNT` are honoured, and how long Umami keeps the data. The declaration lists the data categories and the
  processor so a policy page generated from the catalog names it.
- **The feature sets a cookie or storage key, or sends data to a third party.** It declares a category other than `StrictlyNecessary`,
  consent is required, and the sender waits for `state.IsGranted(category)`.
- **Privacy signals.** With `HonorPrivacySignals` on, `Sec-GPC: 1` and `DNT: 1` deny every category except strictly necessary, and the
  analytics leave the request out.

One decision stays with the operator and is not settled by code: whether cookieless analytics needs consent in the operator's
jurisdiction. `AddUmami(configure: options => options.RequireConsent = true)` takes the cautious answer: the declaration then needs
consent, the banner shows, and a page view reaches Umami only with Analytics consent. Self-hosted Umami keeps its rows until they are
deleted, so `Retention` declares a period that the operator has to enforce in Umami's database.

## Storage periods of web analytics

Self-hosted Umami deletes nothing by itself, so a period that the notice names needs a job that enforces it. The
[`umami-retention` command](../tools/SharedKernel.UmamiRetention.Tool/README.md) does this when a scheduler runs it. The notice then
names two periods:

- **Rows about visits** stay for the period that the command gets as `--row-months`. They are personal data: they hold a session id, the
  country, region and city, the browser and the pages of a visit. Declare the same period as `Retention`.
- **Daily totals** stay without a limit. They count views per day, website, page, referring site, country and device type, only
  for groups of at least the configured number of visitors. The
  [engine README](../src/SharedKernel/SharedKernel.UmamiRetention/README.md#why-the-totals-are-no-longer-personal-data) says why they are no longer
  personal data.

Without the scheduled command the first period is not true. Backups of the database need a period of their own.

## Operating in the European Union

The rule that decides whether a banner is needed is not the GDPR but the national law that transposes Art. 5(3) of the ePrivacy
Directive. The GDPR then governs what happens to the data afterwards. The texts below are the ones this package was checked against;
Portugal is the worked example.

- **Portugal, Lei n.º 41/2004, Art. 5.º.** Storing information on the visitor's device, or reading information from it, needs prior
  consent given on clear and complete information (n.º 1). Two exemptions only (n.º 2): storage or access whose only purpose is to carry
  out the transmission, and what is strictly necessary for a service the visitor expressly asked for. The law has no exemption for
  audience measurement. The CNPD runs the offence proceedings (Art. 15.º), and Art. 14.º sets the fines.
- **The CNPD publishes no guidance on cookies.** Its guidance and directive pages list none, so the EDPB texts are the reference for
  a Portuguese site.
- **EDPB Guidelines 2/2023, version 2.0.** Art. 5(3) is not limited to cookies. Relying on protocol data such as the `User-Agent`
  header to collect information "can lead to the application of Article 5(3)" (paragraph 43). Access to an IP address triggers it
  when the address originates from the visitor's equipment, and an operator who cannot show that it does not "has to take all the
  steps pursuant to the Article 5(3)" (paragraph 55). That the article applies does not by itself mean consent is needed: an exemption
  may apply (paragraph 56).
- **EDPB cookie banner taskforce report.** A layer with an accept button needs a reject option too (the position of a vast majority
  of authorities); boxes are not pre-ticked; the reject option is not a link hidden in text or a button with unreadable contrast;
  legitimate interest cannot be the basis for storing or reading cookies (paragraph 24); withdrawing must be easy. `ConsentBanner` and
  `ConsentPreferences` follow these.
- **France's exemption is French practice.** CNIL exempts audience measurement under conditions (the operator's own statistics only,
  anonymous output, no cross-site tracking). A Portuguese operator cannot rely on it as law.

What follows for the choices this repository offers. Each is the operator's decision, and the legal reading needs a lawyer:

| Choice | Banner | What the operator accepts |
| --- | --- | --- |
| Umami page views, no consent (`RequireConsent` off, the default) | none | The reading that a server that only reads what the browser sends anyway, shortens the address before use and keeps statistics for itself either falls outside Art. 5(3) or is harmless enough to defend. The EDPB paragraphs above do not confirm that reading, and Portuguese law names no measurement exemption. |
| Umami page views with consent (`RequireConsent` on) | yes | Visitors who refuse or do not answer are not counted. No reliance on a contested reading. |
| Google tag, GA4 conversions | yes | Cookies and a transfer to Google in the United States; a record of consent that can be shown later; visitors who refuse are not measured. |
| Meta Pixel, Meta conversions | yes | The same for Meta, and Meta's terms require a notice on every page with the pixel. |

A page that changes with the visitor's consent cannot be stored by a shared cache, so every option with a banner gives up shared
caching of pages.

## Checklist for adding a feature to an application

1. List what the feature stores in the browser (cookies, local or session storage) and what it sends to which processor.
2. Pick the category of each item. Use `StrictlyNecessary` only for what the visitor's request cannot work without.
3. Register the `ProcessingDeclaration` from the feature's `AddX()` extension, on the active path only. Name cookie families with a prefix.
4. Give each cookie its real lifetime. A session cookie has `null`.
5. If anything now requires consent, check that the site renders a banner and a preferences page from `IConsentAccessor`.
6. Gate every sender of data in a consent-requiring category on `state.IsGranted(category)`.
7. Update the privacy notice for the feature, including a cookieless one.
8. Run the tests below and review the diff of the approved catalog snapshot. A changed `PrivacyCatalog.Version` asks every visitor again.

## How an application tests it

[`SharedKernel.Testing.Web`](../src/SharedKernel/SharedKernel.Testing.Web/README.md) has two helpers that use only the privacy package.

`PrivacyAssertions.AllCookiesDeclared(response, catalog)` fails when a response sets a cookie that no declaration covers. The message
names cookies, never values:

```csharp
using var response = await client.GetAsync("/");
PrivacyAssertions.AllCookiesDeclared(response, app.Services.GetRequiredService<PrivacyCatalog>());
```

`PrivacyCatalogSnapshot.Render(catalog)` renders the catalog as stable text. Compare it with an approved file so that a change to what
the application stores or sends shows in review:

```csharp
var actual = SnapshotText.Normalize(PrivacyCatalogSnapshot.Render(catalog));
var approved = SnapshotText.Normalize(await File.ReadAllTextAsync("privacy-catalog.approved.txt"));
actual.ShouldBe(approved);
```

Run the first one against every page and endpoint that sets cookies, with the site's real catalog. The consent audit throws in the
Testing environment too, so a test that hosts the site in that environment fails on an undeclared cookie even without the assertion.

## Sample

[`samples/PrivacyConsent/PrivacyConsent.Sample`](../samples/PrivacyConsent/PrivacyConsent.Sample/README.md) wires Umami (off unless its
connection string is set), `AddConsent`, `UseConsent`, `MapConsent`, the culture cookie declaration, a cookie policy page rendered
from the catalog as plain HTML, and a privacy notice page rendered from the operator profile in its settings. It is part of the solution,
so CI builds it. Conversions are not in it.

## Google tag: Basic consent mode only

`GoogleTag` ships Basic consent mode only. Google documents two modes
([Analytics help](https://support.google.com/analytics/answer/9976101),
[Google tag platform](https://developers.google.com/tag-platform/security/concepts/consent-mode)):

- **Basic:** tags are blocked until the visitor consents, and no data is collected before that.
- **Advanced:** tags load before the consent dialog and, while consent is denied, send cookieless pings. The pings carry a timestamp,
  the user agent, the referrer, the consent state and a random number per page load. The IP address reaches Google at network level;
  Google says Analytics does not store or log it and Ads truncates it. No first-party analytics cookie is read or written while
  consent is denied.

The package loads nothing from Google until a signal is granted, which is Basic. The consent state is written on every page, and
`gtag.js` is requested only after a grant (Analytics, or Marketing with `AdvertisingSignals` on).

**Why not Advanced.** EDPB Guidelines 2/2023
on the technical scope of Art. 5(3) ePrivacy (version 2.0, adopted 7 October 2024), paragraphs 47 to 51, say that tracking pixels and
tracking links are covered: distributing the pixel, or the applicative logic (usually JavaScript), is an instruction to the terminal
equipment to send information back, and that is "gaining access" under Art. 5(3). Applying this to Google's Advanced pings is **our
engineering reading**, not an EDPB statement about Google, and it is not legal advice. It is why the package does not ship Advanced.

**Trade-off.** Google's GA4 behavioral modelling needs tags loaded before consent, so it is not available in Basic. Google quotes the
thresholds at [support.google.com/analytics/answer/11161109](https://support.google.com/analytics/answer/11161109): at least 1,000
events per day with `analytics_storage` denied for at least 7 days, and 1,000 daily users with it granted on at least 7 of the previous
28 days. With Basic, visitors who refuse are not measured.

**If an operator adds Advanced mode themselves**, the privacy notice must say at least:

- that Google tags load before the consent dialog and send pings while consent is denied;
- which data the pings carry (the list above);
- that Google is a recipient;
- the legal basis the operator chose, and why;
- that no cookie is set or read while consent is denied;
- how a visitor withdraws;
- the international transfer of the data.

**Not covered by a cited source.** This document cites no CNIL, DSK, Dutch AP, Garante or ANPD position on Advanced mode and no text
of the Google EU user consent policy, and makes no claim about either.

## Proof of consent and the consent cookie

- **Duration.** [CNIL](https://www.cnil.fr/fr/cookies-et-traceurs-comment-mettre-mon-site-web-en-conformite) and its FAQ recommend
  remembering consent and refusal for 6 months, and say the operator must be able to prove consent. The default `Lifetime` of 182 days
  matches. CNIL treats the cookie that keeps the visitor's choice as exempt.
- **ASP.NET Core's own cookie.** `.AspNet.Consent` lives 365 days, has the value `yes`, is unsigned and can be written by client script
  (`src/Security/CookiePolicy/src/CookiePolicyOptions.cs` in `dotnet/aspnetcore`). This package does not use it.
- **ANPD.** The guide says the controller must prove that consent was obtained, that recording and documenting all requirements is good
  practice ("é uma boa prática o registro e a documentação"), and that revoking must be simple and free, "de forma similar ao
  procedimento utilizado para obtê-lo". Withdrawal here is one POST to `/consent/reject` or the preferences form, and it also expires the
  cookies of the withdrawn categories (see the consent package README).

**Design decision.** The consent cookie stays unsigned and `HttpOnly`, and carries the catalog version. A forged cookie only changes what
the forger's own visit receives. **The cookie is not proof of consent.** Proof needs a server-side record (GDPR Art. 7(1): the
controller must be able to demonstrate consent). `AddConsentRecordStore<TStore>()` turns it on: each decision writes a `ConsentRecord`
with a random id, the UTC time, the catalog version, the categories, the action and the application's `NoticeVersion`, and no IP address
or user agent, and the cookie carries the id. The application supplies the store and decides its retention and legal basis; the record
is itself personal data. With a store registered, a grant that cannot be recorded is not honoured: no consent cookie is kept and the
visitor is asked again, while a refusal is remembered without a record.

**Not covered by a cited source:**

- AEPD's 24 months, and EDPB Guidelines 05/2020 on Art. 7(1);
- whether any regulator mandates a version string;
- ICO guidance on duration;
- removal of cookies on withdrawal, which this implementation does as best practice.

## Sources

The design relies on these.

| Source | Used for |
| --- | --- |
| WordPress privacy policy text API (`wp_add_privacy_policy_content`, developer documentation on suggesting text for the site privacy policy) | Each plugin contributes its own policy text, so the policy comes from what is active. |
| [ASP.NET Core GDPR support](https://learn.microsoft.com/aspnet/core/security/gdpr) | Consent cookie, essential cookies, `CookiePolicyOptions`, the consent feature. |
| Google Consent Mode v2 (Google tag platform consent documentation) | Consent state per purpose that senders read before sending. |
| Meta Pixel GDPR guidance (Meta for Developers and Business Help) | A pixel is a sender that waits for consent. |
| [ANPD cookie guide](https://www.gov.br/anpd/pt-br/centrais-de-conteudo/materiais-educativos-e-publicacoes/guia-orientativo-cookies-e-protecao-de-dados-pessoais.pdf) (Guia Orientativo: Cookies e Proteção de Dados Pessoais, Brazil) | Necessary versus not necessary cookies, functionality cookies (language, region), equal-format accept, reject and manage buttons, consent-based cookies off by default. |
| [Article 29 Working Party, Opinion 04/2012 (WP194)](https://ec.europa.eu/justice/article-29/documentation/opinion-recommendation/files/2012/wp194_en.pdf) | Section 3.6: a language preference cookie is exempt only when the visitor asked for it and only for a session or a short time. |
| [CNIL, cookies and trackers: what the law says](https://www.cnil.fr/fr/cookies-et-traceurs-que-dit-la-loi) | A cookie that keeps the visitor's consent choice is exempt; accepting and refusing must be equally simple; withdrawal must be simple. |
| [Meta Business Tools terms](https://www.facebook.com/legal/technology_terms) | The operator warrants a legal basis and, where device storage needs consent (the EU is named), verifiable consent; the UK and Brazil are not named. |
| [Google Analytics consent mode (basic and advanced)](https://support.google.com/analytics/answer/9976101) | Basic mode blocks tags until consent; advanced mode loads them and sends cookieless pings. |
| [CNIL, how to bring a website into compliance](https://www.cnil.fr/fr/cookies-et-traceurs-comment-mettre-mon-site-web-en-conformite) and the CNIL FAQ | Remember consent and refusal for 6 months; the operator must be able to prove consent. |
| [Google tag platform, consent mode](https://developers.google.com/tag-platform/security/concepts/consent-mode) | Basic and Advanced mode, the data of the cookieless pings. |
| [Google Analytics, modelling thresholds](https://support.google.com/analytics/answer/11161109) | Thresholds for GA4 behavioral modelling. |
| EDPB Guidelines 2/2023, version 2.0, 7 October 2024, paragraphs 47 to 51 | Tracking pixels and links fall under Art. 5(3) ePrivacy; applying it to Google's pings is this document's own reading. |
| [GDPR](https://gdpr-info.eu/) (an unofficial copy of Regulation (EU) 2016/679) | Art. 13, 15 to 22, 27 and 37: what a notice states, the rights, the representative and the officer. |
| [LGPD, Law 13.709/2018](https://www.planalto.gov.br/ccivil_03/_ato2015-2018/2018/lei/l13709.htm) | Art. 9, 18, 33 and 41: what a notice states, the rights, international transfers and the officer. |
| Resolução CD/ANPD nº 2/2022, Art. 11 | The exemption of small agents from naming an officer. |

Anything this document says about Brazilian or European law is the engineering reading of those texts, not an interpretation of the
law.
