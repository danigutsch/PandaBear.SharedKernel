# PandaBear.SharedKernel.Branding.AspNetCore

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

ASP.NET Core endpoints for revisioned branding settings.

## Usage

```csharp
builder.Services.AddBrandingHttp(builder.Configuration, new BrandingEndpointOptions
{
    AllowedFontFamilies = fonts,
    DefaultSettings = defaults,
    ReadPolicy = "branding.read",
    WritePolicy = "branding.write",
    AdditionalValidation = settings => BrandingSiteTheme.Validate(settings, fonts),
});
app.MapBrandingEndpoints();
```

The host registers the stores (`AddBrandingStore`), an `IMalwareScanner`, output caching, request timeouts middleware and the
authorization policies it names in the options. The module owns the versioned routes: public `GET /api/v1/public/branding` (output
cached, anonymous) and `GET /api/v1/public/branding/logo/{sha256}` (immutable); management `GET` and `PUT /api/v1/branding/settings`,
and `PUT` and `DELETE /api/v1/branding/settings/logo`. Every management write needs `If-Match` with the strong tag of the revision it
edits (`"<epoch>:<revision>"`), and a lost race is a failed precondition. Settings can only keep or clear the stored logo; a new logo
arrives by upload.

`BrandingLogoIntake` implements `IBrandingLogoIntake` on top of `ImageUploadIntake` from `PandaBear.SharedKernel.ImageIntake`: it allows only
PNG, JPEG and WebP, scans the raw bytes for malware first, then checks the file signature and rejects animation, and re-encodes the sanitized
image to a bounded WebP. A scanner outage is `503`. Replace the registration to use another intake.

Limits, rate limit permits and the CORS policy are options. The meter is `BrandingTelemetryNames.Name` (`SharedKernel.Branding.AspNetCore`) with the
instruments `sharedkernel.branding.cache.requests`, `sharedkernel.branding.cache.invalidations` and `sharedkernel.branding.settings.source_revision`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Branding.AspNetCore`. C# namespace: `SharedKernel.Branding.AspNetCore`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed.
This README does not imply availability on nuget.org.
