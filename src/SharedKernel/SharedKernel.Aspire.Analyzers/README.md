# SharedKernel.Aspire.Analyzers

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Analyzer project for SharedKernel Aspire conventions.

## Purpose

This Roslyn component reports diagnostics for Aspire-specific repository rules. It keeps optional
Aspire conventions out of broad repository-wide style analyzer packages.

## Diagnostics

| ID | Default severity | Purpose |
| --- | --- | --- |
| `SKASPIRE001` | Warning | Aspire container image pins should pair `WithImageTag(...)` with `WithImageSHA256(...)` and use bare verified digests. |

### SKASPIRE001

Repository Aspire resources must pin both a human-readable image tag and a verified SHA-256 digest. Do not commit placeholder digests or include the sha256: prefix in WithImageSHA256.

Message: `Aspire container image call '{0}' should pair WithImageTag with WithImageSHA256 using a verified bare 64-character digest without the sha256: prefix`

A tag passed as the `tag` argument of `WithImage` or `AddContainer` counts as the image tag.

## Configuration

Use `.editorconfig` to tune analyzer behavior:

```ini
dotnet_diagnostic.SKASPIRE001.severity = warning
```

## Package boundary

This package owns Aspire-specific diagnostics. Keep repository-wide style rules in
`SharedKernel.Style.Analyzers`, test-only rules in `SharedKernel.Testing.Analyzers`, and mediator
rules in `SharedKernel.Mediator.Analyzers`.

## See Also

- [SharedKernel.Aspire.CodeFixes](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Aspire.CodeFixes/README.md)
- [Aspire official documentation](https://aspire.dev)

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Aspire.Analyzers`. C# namespace: `SharedKernel.Aspire.Analyzers`. Assembly/project identity: `SharedKernel.Aspire.Analyzers`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
