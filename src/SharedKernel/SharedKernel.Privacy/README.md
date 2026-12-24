# SharedKernel.Privacy

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Host-agnostic privacy declarations. A feature that an application adds states what it stores in the visitor's browser and what it sends
to which processor; a catalog aggregates the statements of every active feature. A consent banner, a consent record, a policy page, a
cookie audit and the senders that wait for consent derive from the catalog, so they cannot disagree about what the application does.
The package has no ASP.NET reference; `PandaBear.SharedKernel.AspNetCore.Consent` builds the banner endpoints and the cookie audit on it.

## Usage

The whole model, what derives from the catalog, a checklist and how to test it are in [Privacy and consent](../../../docs/privacy-and-consent.md).

A feature registers its declaration from its own `AddX()` extension, only when the feature is active:

```csharp
using SharedKernel.Privacy;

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

`AddProcessingDeclaration` also registers the `PrivacyCatalog` singleton of every registered declaration. A feature that is not added
registers nothing, so the catalog never lists a cookie that the application cannot set. Registering the same declaration twice changes
nothing; a different declaration of the same feature and purpose throws.

| Type | Declares |
| --- | --- |
| `ProcessingDeclaration` | one purpose of one feature: category, cookies, other browser storage keys, a `DataFlowDeclaration`, `RequiresConsent` |
| `CookieDeclaration` | a cookie name, or a name prefix for a family such as `.AspNetCore.Antiforgery.`, with purpose, lifetime (`null` for a session cookie), category and first-party flag |
| `DataFlowDeclaration` | what is sent: data categories, the processor that receives them, retention |
| `RetentionPeriod` | how long data is kept: an exact length (a `TimeSpan` converts implicitly) or calendar months or years (`FromMonths(13)`, `FromYears(5)`) |
| `ProcessorDeclaration` | who receives data: name, recipient (the name that pages show, by default the name), country or region, self-hosted flag, privacy notice link |
| `ConsentCategory` | `StrictlyNecessary`, `Functional`, `Analytics`, `Marketing` |
| `OperatorProfile` | the facts about the operator that a privacy notice states and the catalog cannot know |

Arguments are validated: no blank names, purposes, storage keys or data categories, no cookie declared twice in one declaration.

## When consent is required

`RequiresConsent` is `true` for every category except `StrictlyNecessary`, which never requires it. A declaration may set it to
`false` only when it stores nothing in the browser (no cookie, no storage key) and its processor is self-hosted, as the cookieless,
self-hosted Umami page views of `SharedKernel.AspNetCore.WebAnalytics` do. Any other combination throws. Whether the law accepts that
reading for a given site is the operator's decision; the declaration records it and the catalog exposes it.

## The catalog

`PrivacyCatalog` is immutable.

- It refuses two declarations that claim the same cookie name or overlapping prefixes (a name that starts with another declaration's
  prefix, or one prefix that starts with another). The `InvalidOperationException` names the cookie names and both features and never a
  cookie value. `AddProcessingDeclaration` builds the catalog on first use, so a host that resolves it at start fails there.
- `CategoriesRequiringConsent` and `RequiresConsent` say whether a banner is needed and for which categories. A catalog where nothing
  requires consent needs no banner.
- `Covers(cookieName)` returns the declaration that claims a cookie, or `null`; `FindCookie(cookieName)` returns the cookie declaration
  with its own category. Names are compared case-sensitively, as browsers do.
- `Version` is 16 lowercase hexadecimal characters of a SHA-256 hash of a canonical, length-prefixed text of the declarations. It does
  not depend on registration order, culture or machine, and changes when any declaration, including a purpose text, changes. A consent
  that stores another version is stale and asks again. Declare a text once, in one language: `ConsentTexts.DeclaredText` of
  `PandaBear.SharedKernel.Blazor.Consent` translates it when a page shows it, outside the version.
  `ProcessorDeclaration.Recipient` is outside the version too, so features that declare one party under different names can name it
  one way on every page. When the data goes to another party, change `Name`.
- A retention of an exact length enters the version by its length and one in months by its months, so restating 396 days as 13 months
  changes the version.

## The operator profile

`OperatorProfile` holds what a deployment says about its operator: legal name, postal address, contact e-mail, identification lines,
regions, data protection officer, representative, supervisory authorities, regimes, legal bases, retention and transfer safeguards. It is a plain
model without validation. `AddOperatorProfile` of `PandaBear.SharedKernel.AspNetCore.Consent` reads it from settings and checks it, and
`PrivacyNotice` of `PandaBear.SharedKernel.Blazor.Consent` renders it. The settings are in
[Privacy and consent](../../../docs/privacy-and-consent.md#the-operator-profile-and-the-privacy-notice).

- `IsTransfer(processor)` is `true` when the processor is not self-hosted and its region is not one of `Regions`.
- `FindTransfer(processor)` returns the configured safeguard that names the processor (`Name`), else the one that names
  its `Recipient`, else the one that names its region, else `null`.
- `FindLegalBasis(feature)` returns the configured basis of a feature, or `null`.
- `For(culture)` returns the profile of the culture from `Localized`, else of its nearest parent culture, else the profile itself. Each
  localized profile is complete.

`PrivacyRegime` (`Gdpr`, `Lgpd`) and `TransferSafeguard` (`AdequacyDecision`, `StandardContractualClauses`, `Consent`) and `LegalBasis`
(`LegitimateInterests`, `Contract`, `LegalObligation`) are closed sets.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Privacy`. C# namespace: `SharedKernel.Privacy`. Assembly/project identity: `SharedKernel.Privacy`. It
has no package dependencies.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private
feed. This README does not imply availability on nuget.org.
