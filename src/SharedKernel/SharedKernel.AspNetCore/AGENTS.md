# AGENTS.md

Instructions for `src/SharedKernel/SharedKernel.AspNetCore/`.

## Scope and precedence

- Applies only to files under `src/SharedKernel/SharedKernel.AspNetCore/`.
- Intended for reusable ASP.NET Core primitives that applications explicitly opt into.
- The ASP.NET Core family is split by concern. This core stays light (shared framework and `SharedKernel.InputNormalization` only)
  and holds security headers, forwarded headers, CORS, the immutable file endpoint, permanent redirects, status-code pages with excluded prefixes, the redirect for a stale form post, the unhandled-exception handler and the telemetry names. Add a new
  package for a concern that needs another dependency instead of widening the core:
  `SharedKernel.AspNetCore.Authentication` (the only ASP.NET Core family package that references JwtBearer;
  the test package `SharedKernel.Testing.AspNetCore` references it too, for its test authentication), `SharedKernel.AspNetCore.RateLimiting`,
  `SharedKernel.AspNetCore.Localization`, `SharedKernel.AspNetCore.Seo`, `SharedKernel.AspNetCore.WebAnalytics` and
  `SharedKernel.Idempotency.AspNetCore`.
- `InternalsVisibleTo` names only test assemblies (`SKSTYLE030`). The sibling packages do not see the core's internals: each one
  reports its own events, links the small internal helpers it shares with the core (`TelemetryGuard.cs`, `TelemetryHttpContext.cs`)
  with `<Compile Include="..." Link="..." />`, and calls the core only through its public API, such as `DeclareRemoteAddressPolicy`.

## Rules

- Keep this project focused on host-agnostic ASP.NET Core helpers.
- Do not add application-specific policy names, limits, origins, routes, roles, or claims. Provider-neutral
  claim-type conventions used by configurable host mappings are allowed.
- Public APIs should include XML doc comments and remain safe for reuse by multiple ASP.NET Core projects.
- Prefer small extension methods over framework layers.

## References

- `AGENTS.md` (repository root)
- `docs/development.md`
- `docs/package-development.md`
