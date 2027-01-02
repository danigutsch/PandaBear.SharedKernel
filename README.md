# PandaBear.SharedKernel

[![Build](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Reusable .NET building blocks for services and libraries: explicit results, generated mediation, typed HTTP outcomes, persistence integrations, and testing helpers.

**Preview:** APIs may change. Packages are not published to NuGet.org yet; use a validated preview candidate from a [successful build](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml).

## Find the right package

Each package has its own README with requirements and examples.

| When you need to | Packages |
| --- | --- |
| Represent success, validation failures, and optional values | [Results](src/SharedKernel/SharedKernel.Results/README.md) |
| Model domains and dispatch requests or events | [Domain](src/SharedKernel/SharedKernel.Domain/README.md) · [Mediator](src/SharedKernel/SharedKernel.Mediator/README.md) |
| Handle HTTP outcomes, uploads, caching, and API versions | [HttpClients](src/SharedKernel/SharedKernel.HttpClients/README.md) · [HTTP caching](src/SharedKernel/SharedKernel.HttpCaching.AspNetCore/README.md) · [API versioning](src/SharedKernel/SharedKernel.ApiVersioning/README.md) |
| Cache read models in memory with a shared revision across hosts | [Caching](src/SharedKernel/SharedKernel.Caching/README.md) |
| Tell pages and workers that data changed, by channel and key, so they load it again instead of polling | [Change signals](src/SharedKernel/SharedKernel.ChangeSignals/README.md) · [PostgreSQL change signals](src/SharedKernel/SharedKernel.ChangeSignals.Npgsql/README.md) |
| Secure and operate an ASP.NET Core host | [AspNetCore](src/SharedKernel/SharedKernel.AspNetCore/README.md) · [Authentication](src/SharedKernel/SharedKernel.AspNetCore.Authentication/README.md) · [BFF tokens](src/SharedKernel/SharedKernel.AspNetCore.Authentication.Bff/README.md) · [BFF on PostgreSQL](src/SharedKernel/SharedKernel.AspNetCore.Authentication.Bff.Npgsql/README.md) · [Rate limiting](src/SharedKernel/SharedKernel.AspNetCore.RateLimiting/README.md) · [Rate limiting on Redis](src/SharedKernel/SharedKernel.AspNetCore.RateLimiting.Redis/README.md) · [Localization](src/SharedKernel/SharedKernel.AspNetCore.Localization/README.md) · [SEO](src/SharedKernel/SharedKernel.AspNetCore.Seo/README.md) · [Idempotency for ASP.NET Core](src/SharedKernel/SharedKernel.Idempotency.AspNetCore/README.md) |
| Count page views server-side into a self-hosted Umami | [Web analytics](src/SharedKernel/SharedKernel.AspNetCore.WebAnalytics/README.md) · [Umami for Aspire](src/SharedKernel/SharedKernel.Aspire.Hosting.Umami/README.md) |
| Enforce a storage period on a self-hosted Umami: old rows become anonymous daily totals and are deleted | [Umami retention](src/SharedKernel/SharedKernel.UmamiRetention/README.md) · [Umami retention tool](tools/SharedKernel.UmamiRetention.Tool/README.md) |
| Declare what features store in the browser and send to processors, as one versioned catalog | [Privacy](src/SharedKernel/SharedKernel.Privacy/README.md) · [Consent for ASP.NET Core](src/SharedKernel/SharedKernel.AspNetCore.Consent/README.md) |
| Show HTTP failures, validation, and uploads accessibly in Blazor | [Blazor](src/SharedKernel/SharedKernel.Blazor/README.md) |
| Page a QuickGrid from an API | [QuickGrid paging](src/SharedKernel/SharedKernel.Blazor.QuickGrid/README.md) |
| Let a site owner edit the site theme in an admin form | [Site editing](src/SharedKernel/SharedKernel.Blazor.Site.Editing/README.md) |
| Ask visitors for consent and load Google and Meta tags only after it | [Consent for Blazor](src/SharedKernel/SharedKernel.Blazor.Consent/README.md) |
| Add database-specific persistence and coordination | [Entity Framework Core](src/SharedKernel/SharedKernel.EntityFrameworkCore/README.md) · [PostgreSQL](src/SharedKernel/SharedKernel.Npgsql/README.md) · [PostgreSQL rules](src/SharedKernel/SharedKernel.PostgreSql/README.md) · [EF Core PostgreSQL](src/SharedKernel/SharedKernel.EntityFrameworkCore.Npgsql/README.md) · [SQLite](src/SharedKernel/SharedKernel.EntityFrameworkCore.Sqlite/README.md) · [Idempotency](src/SharedKernel/SharedKernel.Idempotency.Abstractions/README.md) · [Leased PostgreSQL jobs](src/SharedKernel/SharedKernel.Scheduling.Npgsql/README.md) · [EF Core telemetry](src/SharedKernel/SharedKernel.Observability.EntityFrameworkCore/README.md) |
| Work with durable events and integration messages | [Event sourcing](src/SharedKernel/SharedKernel.EventSourcing/README.md) · [Integration events](src/SharedKernel/SharedKernel.Messaging.IntegrationEvents/README.md) |
| Take an uploaded raster image through scanning, sanitizing, and decode limits | [Image intake](src/SharedKernel/SharedKernel.ImageIntake/README.md) |
| Accept JPEG, PNG, WebP, and WOFF2 uploads by their bytes | [Upload sanitizing](src/SharedKernel/SharedKernel.UploadSanitizing/README.md) |
| Protect secrets at rest with AES-256-GCM, a key ring and a purpose; derive and open Bitwarden-compatible vault keys | [Cryptography](src/SharedKernel/SharedKernel.Cryptography/README.md) |
| Take homelab tool credentials from a site's encrypted store (not packed) | [Custody](src/SharedKernel/SharedKernel.Custody/README.md) |
| Rewind bounded uploads for multiple passes, write private files, and claim, create privately, copy and remove directories | [IO](src/SharedKernel/SharedKernel.IO/README.md) · [IO analyzers](src/SharedKernel/SharedKernel.IO.Analyzers/README.md) |
| Hash ordered fields, fingerprint canonical JSON, and sign with rotating keys | [Integrity](src/SharedKernel/SharedKernel.Integrity/README.md) |
| Decode Bech32 and encode Base32 | [Encodings](src/SharedKernel/SharedKernel.Encodings/README.md) |
| Find secrets in text, and inspect and convert SSH private keys | [Secret scanning](src/SharedKernel/SharedKernel.SecretScanning/README.md) |
| Model photo albums | [Galleries](src/SharedKernel/SharedKernel.Galleries/README.md) |
| Edit a site brand as revisions | [Branding](src/SharedKernel/SharedKernel.Branding/README.md) · [Branding for Entity Framework Core](src/SharedKernel/SharedKernel.Branding.EntityFrameworkCore/README.md) · [Branding for ASP.NET Core](src/SharedKernel/SharedKernel.Branding.AspNetCore/README.md) |
| Run coding agents with file tools, sandboxed commands, skills and limits, and record every step | [AI agents](src/SharedKernel/SharedKernel.AI.Agents/README.md) |
| Give agents the tools of Model Context Protocol servers: only granted tools, off when their description changes | [AI agents with MCP](src/SharedKernel/SharedKernel.AI.Agents.Mcp/README.md) |
| Ask free, local or private chat models through one `IChatClient` that never relaxes its rules | [AI models](src/SharedKernel/SharedKernel.AI.Models/README.md) |
| Read the settings that a repository has for coding agents and decide whether an issue is ready for one | [AI repositories](src/SharedKernel/SharedKernel.AI.Repositories/README.md) |
| Read the headings of a Markdown document with their anchors | [Markdown](src/SharedKernel/SharedKernel.Markdown/README.md) |
| Record content licensing, provenance, and attribution | [Content rights](src/SharedKernel/SharedKernel.ContentRights/README.md) |
| Model sellable programmes such as tours | [Offerings](src/SharedKernel/SharedKernel.Offerings/README.md) |
| Model typed page sections and render them in Blazor | [Page sections](src/SharedKernel/SharedKernel.PageSections/README.md) · [Page sections for Blazor](src/SharedKernel/SharedKernel.PageSections.Blazor/README.md) |
| Parse simple comma-delimited rows and detect duplicates | [Tabular](src/SharedKernel/SharedKernel.Tabular/README.md) |
| Model installed packages, prepare package sources, install what is missing, and install pinned release assets | [Packages](src/SharedKernel/SharedKernel.Packages/README.md) |
| Preview and apply ordered changes with a privilege decision per change and a fresh check afterwards | [Convergence](src/SharedKernel/SharedKernel.Convergence/README.md) |
| Wire Aspire hosts | [Service defaults](src/SharedKernel/SharedKernel.ServiceDefaults/README.md) · [Aspire hosting](src/SharedKernel/SharedKernel.Aspire.Hosting/README.md) · [Keycloak for Aspire](src/SharedKernel/SharedKernel.Aspire.Hosting.Keycloak/README.md) · [LiteLLM for Aspire](src/SharedKernel/SharedKernel.Aspire.Hosting.LiteLlm/README.md) |
| Build focused tests and container-backed integration tests | [Testing](src/SharedKernel/SharedKernel.Testing/README.md) · [Integration testing](src/SharedKernel/SharedKernel.IntegrationTesting/README.md) · [SQLite testing](src/SharedKernel/SharedKernel.Testing.Sqlite/README.md) · [Event store double](src/SharedKernel/SharedKernel.Testing.EventSourcing/README.md) · [Idempotency store double](src/SharedKernel/SharedKernel.Testing.Idempotency/README.md) |
| Keep secrets in git as age and SOPS files | [Secrets](src/SharedKernel/SharedKernel.Secrets/README.md) · [age](src/SharedKernel/SharedKernel.Secrets.Age/README.md) · [sops](src/SharedKernel/SharedKernel.Secrets.Sops/README.md) |
| Automate documentation, package maintenance, and CI validation | [Documentation tool](tools/SharedKernel.Documentation.Tool/README.md) · [Versioning tool](tools/SharedKernel.Versioning.Tool/README.md) · [CI tool](tools/SharedKernel.CI.Tool/README.md) |
| Run configured k6 load scenarios against local targets | [k6 tool](tools/SharedKernel.K6.Tool/README.md) |
| Run untrusted commands in disposable containers without network or privileges | [Sandbox containers](src/SharedKernel/SharedKernel.Sandbox.Containers/README.md) |
| Probe what a sandboxed environment allows | [Sandbox tool](tools/SharedKernel.Sandbox.Tool/README.md) |
| Give agents GitHub-signed commits and narrowed tokens through a GitHub App | [GitHub App](src/SharedKernel/SharedKernel.GitHubApp/README.md) · [GitHub App tool](tools/SharedKernel.GitHubApp.Tool/README.md) |
| Land pull requests as a merge train and land a stack of pull requests with one round of checks, on a forge without a merge queue; create restricted Forgejo accounts for coding agents and their access tokens | [Forge](src/SharedKernel/SharedKernel.Forge/README.md) · [Forgejo provider](src/SharedKernel/SharedKernel.Forge.Forgejo/README.md) · [Forge tool](tools/SharedKernel.Forge.Tool/README.md) |
| Compare declared packages, their sources, and pinned release assets with a host, and install them on request | [Packages tool](tools/SharedKernel.Packages.Tool/README.md) |
| Converge user services, power timeouts, firewalls, libvirt networks, home directory and private files, dconf keys, the login shell and groups, systemd drop-ins, WSL settings, and a container engine reached through SSH of a workstation, create a virtual machine behind an allowlist proxy, prune Podman, and bridge GitHub CLI credentials | [Workstation](src/SharedKernel/SharedKernel.Workstation/README.md) · [Workstation tool](tools/SharedKernel.Workstation.Tool/README.md) |
| Manage the apps of an Android phone through adb, check release pins, and draw QR codes | [Android](src/SharedKernel/SharedKernel.Android/README.md) · [Android tool](tools/SharedKernel.Android.Tool/README.md) |
| Check the age of restic backups, prove a restore of declared files, and run a scheduled backup on Windows | [Backups](src/SharedKernel/SharedKernel.Backups.Restic/README.md) · [Backups tool](tools/SharedKernel.Backups.Tool/README.md) |
| Manage age keys and SOPS files, and verify recipients | [Secrets tool](tools/SharedKernel.Secrets.Tool/README.md) |
| Merge and migrate password vault exports offline | [Vault manager tool](tools/SharedKernel.VaultManager.Tool/README.md) |
| Keep a command-line tool a thin wrapper over libraries | [Command-line analyzers](src/SharedKernel/SharedKernel.CommandLine.Analyzers/README.md) |

## Quick start

Packages are not on NuGet.org yet. Put a verified preview candidate's `.nupkg` files in a local feed, then add a package from it:

```text
dotnet add package PandaBear.SharedKernel.Results --version <preview-version> --source <candidate-feed>
```

Make expected outcomes explicit:

```csharp
using SharedKernel.Results;

public static class Example
{
    public static Result<int> ParseCount(string text)
        => int.TryParse(text, out var value) && value >= 0
            ? Result.Ok(value)
            : Result.Invalid<int>("Count is invalid.", "count", "Use a non-negative integer.");
}
```

How to get and verify a candidate is in the [release policy](docs/release-policy.md#trying-a-preview-candidate). The [Results sample](samples/Results/BasicResults.Sample/README.md) shows composition, optional values, and asynchronous flows.

## Documentation

- [Documentation index and architecture](docs/README.md)
- [Development: clone, build, and test](docs/development.md#clone-build-and-test)
- [Package development, coverage, and validation](docs/package-development.md)
- [Preview versions and release policy](docs/release-policy.md)

## Compatibility

Packages are preview: APIs may change. Package IDs start with `PandaBear.SharedKernel.`; C# namespaces start with `SharedKernel.`. AOT and trimming support depend on the package and its providers; each package README states its supported boundary.

## Contributing, security, support

[Contributing](CONTRIBUTING.md) · [Security](SECURITY.md)

## License

See [LICENSE.txt](LICENSE.txt).
