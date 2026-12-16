# PandaBear.SharedKernel.Branding

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Reusable branding settings contracts, validation, revisioned management and source contracts, integration events, projection rules and HTTP clients.

## Usage

Use `BrandingSettings` and contract constants for reusable branding validation, `IBrandingSettingsStore` for persistence abstraction, and the public branding client with an explicitly configured `HttpClient`. DTOs and routes describe the reusable contract; the host owns authorization, endpoint base addresses, persistence, cache policy, and application defaults.

## Revisioned branding

One authoritative source holds the settings as numbered revisions inside a lineage (`SourceEpoch`, `SourceRevision`); consumers keep a
projection of it. This package holds the parts that need no storage provider:

| Part | Types |
| --- | --- |
| Management client with strong entity tags | `IBrandingManagementClient`, `BrandingManagementClient`, `BrandingManagementSettingsDto`, `BrandingManagementDocument`, `BrandingEntityTags` |
| Source contracts | `IBrandingSettingsRevisionStore`, `IBrandingSourceRecovery`, `BrandingSettingsSnapshot`, `BrandingReseedPublication`, `BrandingRevisionConflictException` |
| Content-addressed logo | `BrandingLogo` (WebP bytes addressed by their SHA-256), `BrandingLogoPath`, `BrandingLogoLimits`, `IBrandingLogoIntake` |
| Event contract | `BrandingSettingsChangedIntegrationEvent` (`branding.settings.changed`, version 1), `BrandingEventLimits` and `BrandingEventJson`, in `SharedKernel.Branding.IntegrationEvents`. `BrandingEventJson.TypeInfoResolver` and `BrandingEventJson.TypeInfo` publish the source-generated JSON metadata: chain the resolver into a consumer `JsonSerializerOptions` (or an AsyncAPI schema generator) with `JsonTypeInfoResolver.Combine` instead of copying the event |
| Consumer projection rules | `BrandingProjectionRules`, `BrandingProjectionApplier`, `BrandingProjectionRecoveryService`, `IBrandingProjectionStore`, in `SharedKernel.Branding.Projection` |

The applier orders revisions: a newer revision replaces the projection, an equal or older one is acknowledged, a deterministic rejection
is recorded and never blocks later revisions, and an epoch change or a conflicting revision fences the projection
(`BrandingProjectionRecoveringException`) until an operator authorizes exactly one reseed event. `AddBrandingProjection` and
`AddBrandingProjectionRecovery` register the applier and the recovery service; the store comes from
`PandaBear.SharedKernel.Branding.EntityFrameworkCore`.

The logo bound (`BrandingLogoLimits.MaxEncodedBytes`, 40 KiB) and the event name are protocol constants, because the source, the event
and the projection all enforce them. The application chooses the font list, the default settings, the authorization policies and the
upload bounds through the options of the packages that host them.

The mapping of settings onto a site theme lives in `SharedKernel.Blazor.Site` (`BrandingSiteTheme`); this package does not depend on it.

## Install and example

The following placeholders are intentional: replace `<validated-candidate-version>` with a candidate that has actually been built and validated, and `<private-candidate-feed>` with its private local feed. The placeholders do not identify a published package version. The code requires the package's target runtime; integration examples assume application-owned host/provider configuration.

```text
dotnet add package PandaBear.SharedKernel.Branding --version <validated-candidate-version> --source <private-candidate-feed>
```

```csharp
using SharedKernel.Branding;

public static class Example
{
    public static async Task<BrandingSettingsDto> Read(
        HttpClient configuredClient, CancellationToken ct)
    {
        var client = new BrandingApiClient(configuredClient);
        return await client.GetPublicSettings(ct);
    }
}
```

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Branding`. C# namespace: `SharedKernel.Branding`. Assembly/project identity: `SharedKernel.Branding`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
