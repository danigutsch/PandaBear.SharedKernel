# SharedKernel.Mediator.CodeFixes

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Code-fix project for `SharedKernel.Mediator`.

## Purpose

This Roslyn component is reserved for focused fixes that pair with the analyzer diagnostics in the
mediator toolchain.

## Current State

The project now provides safe fixes for the currently implemented generator diagnostics:

- `SKMED001` can generate a missing handler file when no handler candidate exists.
- `SKMED003` can repair the explicit-interface-only handler shape by adding a public forwarding
  `Handle(...)` method.
- `SKMED004` can add the missing public `CancellationToken ct` parameter to a handler `Handle(...)`
  method.
- `SKMED006` can replace an incorrect forwarded cancellation token with the in-scope `ct`.
- `SKMED007` can add `[EnumeratorCancellation]` to async stream handler and pipeline
  `Handle(...)` iterator parameters.
- `SKMED010` can make an inaccessible registration type public. It does not add
  `InternalsVisibleTo(...)`: a grant names only test assemblies (`SKSTYLE030`).
- `SKMED011` can add `[assembly: MediatorModule]` for cross-assembly discovery.

The project also provides safe fixes for closely related compiler diagnostics:

- `CS7036` can add the missing `ct` argument to mediator `Send(...)` calls.
- `CS1503` can add the required mediator request interface to a request type used in `Send(...)`.

Fix All is intentionally limited to the safe bulk-fix set:

- `CS7036`
- `CS1503`
- `SKMED001`
- `SKMED004`
- `SKMED007`
- `SKMED011`

Fix All stays out of behavioral or ordering changes. Those categories remain intentionally manual by
default:

- exception-to-`Result<T>` conversions, which would change error-shaping semantics and belong with
  later result-integration work
- notification ordering repairs such as `SKMED200` and `SKMED201`
- pipeline ordering or applicability repairs such as `SKMED020`, `SKMED021`, `SKMED022`, and
  `SKMED023`
- architecture-rule changes such as `SKMED500`

Unsafe or cross-assembly diagnostics are outside this package's current fix set.

## Dependencies

- `Microsoft.CodeAnalysis.Analyzers`
- `Microsoft.CodeAnalysis.CSharp`
- `Microsoft.CodeAnalysis.CSharp.Workspaces`

## Package boundary

This package owns fixes for mediator diagnostics and closely related compiler diagnostics produced by
mediator usage. Keep fixes local, deterministic, and safe. Do not add repository-wide style fixes,
test-only fixes, or optional-technology fixes here.

## See Also

- [SharedKernel.Mediator.Analyzers](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Mediator.Analyzers/README.md)
- [SharedKernel.Mediator.SourceGenerator](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Mediator.SourceGenerator/README.md)

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Mediator.CodeFixes`. C# namespace: `SharedKernel.Mediator.CodeFixes`. Assembly/project identity: `SharedKernel.Mediator.CodeFixes`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
