# SharedKernel.Testing.Web

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Reusable bUnit element assertions and privacy catalog assertions for SharedKernel web test suites.

## Usage

Use `BunitElementAssertions.HasClass` with the element class list and expected class in bUnit component tests. The caller owns component rendering, service registration, and accessibility expectations.

## Privacy assertions

`PrivacyAssertions.AllCookiesDeclared(response, catalog)` fails when a response sets a cookie that no declaration of the
`PrivacyCatalog` (`PandaBear.SharedKernel.Privacy`) covers. The message names the cookies, never their values. Call it on the
responses of a site's test server, with the catalog the site registered:

```csharp
using var response = await client.GetAsync("/");
PrivacyAssertions.AllCookiesDeclared(response, app.Services.GetRequiredService<PrivacyCatalog>());
```

`PrivacyCatalogSnapshot.Render(catalog)` renders the catalog as stable text: the version, the categories that need consent, and for
every declaration its purpose, category, retention, storage keys, data categories, processor and cookies, sorted and invariant. Compare
it with an approved file, so a change to what the application stores or sends shows in review:

```csharp
var actual = SnapshotText.Normalize(PrivacyCatalogSnapshot.Render(catalog));
var approved = SnapshotText.Normalize(await File.ReadAllTextAsync("privacy-catalog.approved.txt"));
actual.ShouldBe(approved);
```

`SnapshotText` is in `PandaBear.SharedKernel.Testing.Snapshots`; the rendering does not reference it. These helpers live here, with the
other web test helpers, and use only a reference to `PandaBear.SharedKernel.Privacy`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Testing.Web`. C# namespace: `SharedKernel.Testing.Web`. Assembly/project identity: `SharedKernel.Testing.Web`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
