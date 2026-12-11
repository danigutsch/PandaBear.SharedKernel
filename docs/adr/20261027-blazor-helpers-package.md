# Blazor helpers package

Date: 2026-10-27. Status: accepted.

Blazor applications repeat three patterns: mapping a failed HTTP outcome to user copy and showing server validation errors, reporting
handled UI failures, and showing accessible upload status. The helpers live in their own package, `PandaBear.SharedKernel.Blazor`
(namespace `SharedKernel.Blazor`), because `SharedKernel.HttpClients` is host-agnostic and must not bring Blazor to services and tools
that have no UI.

## Decision

- The package references the `Microsoft.AspNetCore.Components.Web` NuGet package, not `FrameworkReference Microsoft.AspNetCore.App`, so
  it works in every Blazor host: Server, WebAssembly, and hybrid. The code needs nothing beyond that package.
- The components are plain C# classes that build their render tree, without the Razor SDK, which would add a compiler step, static web
  asset handling, and generated code to the analyzer surface without adding behavior. A component can move to `.razor` later without
  changing its public API.

This record covers `SharedKernel.Blazor`. The later `SharedKernel.Blazor.Site` and `SharedKernel.Blazor.Site.Editing` render static
server-side sites; they use the Razor SDK and the shared framework.

## Rejected alternatives

- Adding the helpers to `SharedKernel.HttpClients`: every HTTP client consumer would take the Blazor dependencies.
- `FrameworkReference Microsoft.AspNetCore.App`: it limits consumers to projects that use the Web SDK or the shared framework.
- Razor components: see above.

## Cost

- One more preview package with a public API baseline.
- A centrally pinned first-party NuGet dependency, `Microsoft.AspNetCore.Components.Web`, and its `Microsoft.AspNetCore.Components`,
  `Microsoft.JSInterop`, and `Microsoft.Extensions.*` packages, to keep on the ASP.NET Core release train with the other pins.
- A project reference to `SharedKernel.HttpClients`, because the helpers consume `HttpOutcome` and `UploadOperationState`. Consumers
  receive its dependency tree: `Microsoft.Extensions.Http.Resilience` (Polly) and `PandaBear.SharedKernel.Idempotency.Abstractions`.

The [package README](../../src/SharedKernel/SharedKernel.Blazor/README.md) describes the rules the helpers enforce.
