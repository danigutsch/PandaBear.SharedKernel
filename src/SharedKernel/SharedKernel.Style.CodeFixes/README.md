# SharedKernel.Style.CodeFixes

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Code-fix project for repository-wide SharedKernel style conventions.

## Purpose

This Roslyn component provides focused, safe code fixes for the diagnostics in
`SharedKernel.Style.Analyzers`. The fixes apply to C# files. The IDE cannot apply them inside `.razor` files, which the analyzers
check as well.

## Current State

- `SKSTYLE001` can rename a method and its references to remove the `Async` suffix safely.
- `SKSTYLE002` can rename a `CancellationToken` parameter and its references to `ct`
  when the rename does not conflict with an existing `ct` parameter or a `ct`
  declaration in the containing executable scope.
- `SKSTYLE003` can remove a `CancellationToken` default value when no call in the solution relies on it and no optional
  parameter precedes it.
- `SKSTYLE005` can rename generic types that repeat generic arity in the type name.
- `SKSTYLE016` can rename the file to `Type.cs`, or `Type{T}.cs` for a generic type when `Type.cs` is taken. It is not offered when both names exist in the project. Fix All is not offered.
- `SKSTYLE019` replaces a verified failure guard and success projection with `Result.Map`.
- `SKSTYLE006` can replace broad cancellation filters with `ShouldHandleAsFailure(ct)` when the
  operation token is available.
- `SKSTYLE008` can append the `DomainEvent` suffix to domain event types when the target name is
  available.
- `SKSTYLE009` can convert a private command method that only returns `Result.Ok()` to `void`, `Task`,
  or `ValueTask` when all direct callers and result-composition callbacks can preserve the successful
  result.
- `SKSTYLE022` can rename an integration event type to end with `IntegrationEvent`, replacing a trailing `Event`,
  when the target name is available.
- `SKSTYLE021` adds `async` and awaits every task the function returns, rewrites completed tasks returned beside them
  (`Task.CompletedTask`, `Task.FromResult(value)`), and appends `.ConfigureAwait(false)` where `CA2007` is reported for
  the file. It is not offered when a returned task can be `null`.
- `SKSTYLE026` can add the matching `#pragma warning restore` after the statement or member the directive precedes, or
  replace a justified analyzer pragma with `[SuppressMessage]` attributes on the enclosing member, carrying the pragma's
  comment over as the justification. It writes the rule and category as constants when the project has them.
- `SKSTYLE027` can declare a `dynamic` local with the static type of its initializer when every call it is passed to keeps
  its overload and the result keeps its meaning.
- `SKSTYLE035` can declare a variable for the awaited result before the statement, where that keeps the order of evaluation.
- `SKSTYLE032` can declare the member `public`, or drop `internal` from an accessor, unless the member is virtual,
  abstract or would start implementing an interface member.
- `SKSTYLE028` can pass the one non-nullable `TimeProvider` in scope to a `Task.Delay` call, converting a millisecond
  count to `TimeSpan.FromMilliseconds(...)`. It is not offered for `Thread.Sleep`, method groups, or named arguments.
- `SKSTYLE033` can replace the literal rule or category of a suppression with its constant from
  `PandaBear.SharedKernel.CodeAnalysis` and import the namespace.

`SKSTYLE023`, `SKSTYLE024`, and `SKSTYLE025` deliberately offer no code fix: only a person knows why an exception may be
ignored or a diagnostic suppressed, and generated text would be a placeholder that the rules reject. See the analyzer
README's justification rules. `SKSTYLE034` offers none either: only a person can name a shared reason.

`SKSTYLE030` deliberately offers no code fix: whether a grant becomes a public API, moves to its only user, or a
linked source file depends on what the other assembly uses. See the analyzer README's `SKSTYLE030` section.

`SKSTYLE011` deliberately offers no code fix: a safe bound, unit, rejection policy, and ownership
cannot be inferred from a whole-read invocation. Async conversion does not bound allocations;
truncating input or choosing an arbitrary limit changes behavior. Regression tests protect the
absence of individual and bulk actions. See the analyzer README's IO policy for manual remediation.

Fix All is available for `SKSTYLE001`, `SKSTYLE019`, `SKSTYLE021`, `SKSTYLE032`, and `SKSTYLE033`.

## Suppression policy

- Prefer supported non-obsolete Roslyn APIs first.
- If a Roslyn package/version gap forces an obsolete API bridge, keep the suppression scoped to the
  smallest possible block and document why that bridge is still required.
- Do not hide broad analyzer or compiler warnings at the project level just to make a code fix build.

## Package boundary

This package owns fixes for `SharedKernel.Style.Analyzers` diagnostics only. It should not become a
catch-all fix package for testing, mediator, or optional-technology diagnostics. Add a fix here only
when the matching style diagnostic has a local, deterministic, safe remediation.

`SKSTYLE010` is intentionally analyzer-only because its remediation must preserve the caller-specific
not-found detail.

## See Also

- [SharedKernel.Style.Analyzers](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md)
- `docs/CODING_GUIDELINES.md`

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Style.CodeFixes`. C# namespace: `SharedKernel.Style.CodeFixes`. Assembly/project identity: `SharedKernel.Style.CodeFixes`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

`SKSTYLE014` offers a TimeProvider replacement only when one accessible non-nullable provider is in scope and
the edited project compiles. UTC DateTime and both DateTimeOffset clock reads are supported; local DateTime and
Today require a manual timezone/Kind decision. Ambiguous provider selection has no automatic fix or Fix All.
