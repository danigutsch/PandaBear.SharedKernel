# SharedKernel.Style.Analyzers

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Analyzer project for repository-wide SharedKernel style conventions.

## Purpose

This Roslyn component reports diagnostics for repository rules that are intentionally stricter than
the default .NET analyzer set.

## Diagnostics

| ID | Default severity | Purpose |
| --- | --- | --- |
| `SKSTYLE001` | Warning | Method names should not end with `Async` unless an override or interface implementation contract requires it. |
| `SKSTYLE002` | Warning | `CancellationToken` parameters should use the canonical name `ct`. Overrides, interface implementations and lambda discards (`_`) are excluded because a contract fixes the name. |
| `SKSTYLE003` | Warning | `CancellationToken` parameters should not declare default values. Overrides and interface implementations are excluded because callers on the concrete type rely on the contract's default. |
| `SKSTYLE004` | Warning | Source files should not declare more than one top-level type unless they fall under a documented rollout exception. |
| `SKSTYLE005` | Warning | Generic type names should not include suffixes that repeat generic arity. |
| `SKSTYLE006` | Warning | Catch filters should not suppress every `OperationCanceledException` without checking the operation token. |
| `SKSTYLE007` | Warning | Production logging should use source-generated `LoggerMessage` methods instead of direct `ILogger.Log*` calls. |
| `SKSTYLE008` | Warning | Domain event types implementing `IDomainEvent` should end with `DomainEvent`. |
| `SKSTYLE009` | Warning | Methods returning `SharedKernel.Results.Result` or `Result<T>`, including async `Task` or `ValueTask` wrappers, must be able to return a failure `Result`; use a non-`Result` return type when every reachable return is successful. Overrides, interface implementations, and default interface bodies, which implementations override, are excluded. |
| `SKSTYLE010` | Warning | Methods returning `SharedKernel.Results.Result<T>` only as `Ok` or `NotFound` should return `Option<T>`. |
| `SKSTYLE011` | Disabled; opt-in warning | Review whole-input reads in size-sensitive production scopes. |
| `SKSTYLE012` | Warning; requires catalog | Replace exact registered C# string literals with the named canonical field. |
| `SKSTYLE013` | Warning; requires catalog | Correct malformed or ambiguous governed-literal metadata. |
| `SKSTYLE014` | Warning | Use TimeProvider for wall-clock reads. |
| `SKSTYLE015` | Disabled | Require `PropertyNameCaseInsensitive = true` on API JSON serializer contexts. |
| `SKSTYLE016` | Warning | Name a file after its single top-level type; a generic type may use `Name{T}.cs`. |
| `SKSTYLE017` | Warning | Document internal types and members, which `CS1591` does not cover. |
| `SKSTYLE018` | Warning | List every exception a documented, non-private method, constructor, or operator throws in an `<exception>` tag. |
| `SKSTYLE019` | Disabled by default | Use `Result.Map` for a proven guarded success projection. |
| `SKSTYLE021` | Warning | A method, local function, or block-bodied lambda that returns a task from another call must be `async` and await it. |
| `SKSTYLE022` | Disabled; opt-in warning | Concrete types implementing `IIntegrationEvent` should end with `IntegrationEvent`. |
| `SKSTYLE023` | Warning | Explain an empty `catch` block in a comment inside it. |
| `SKSTYLE024` | Warning | Give a `SuppressMessage` or `UnconditionalSuppressMessage` a `Justification` that explains it. |
| `SKSTYLE025` | Warning | End a `#pragma warning disable` with a same-line `//` comment that explains it. |
| `SKSTYLE026` | Warning | Restore a warning disabled inside a file's code in the same file. |
| `SKSTYLE027` | Warning | Avoid the `dynamic` type. |
| `SKSTYLE028` | Warning | Drive a `Task.Delay` or `Thread.Sleep` in production code through a `TimeProvider`. |
| `SKSTYLE029` | Warning | Name a rule that reads exemptions and give a reason in a `[RuleExemption]`. |
| `SKSTYLE030` | Warning | Grant `InternalsVisibleTo` only to test assemblies. |

## Configuration

Use `.editorconfig` to tune analyzer behavior:

```ini
dotnet_diagnostic.SKSTYLE001.severity = warning
dotnet_diagnostic.SKSTYLE002.severity = warning
dotnet_diagnostic.SKSTYLE003.severity = warning
dotnet_diagnostic.SKSTYLE004.severity = warning
dotnet_diagnostic.SKSTYLE005.severity = warning
dotnet_diagnostic.SKSTYLE006.severity = warning
dotnet_diagnostic.SKSTYLE007.severity = warning
dotnet_diagnostic.SKSTYLE008.severity = warning
dotnet_diagnostic.SKSTYLE009.severity = warning
dotnet_diagnostic.SKSTYLE010.severity = warning
dotnet_diagnostic.SKSTYLE021.severity = warning
dotnet_diagnostic.SKSTYLE023.severity = warning
dotnet_diagnostic.SKSTYLE024.severity = warning
dotnet_diagnostic.SKSTYLE025.severity = warning
dotnet_diagnostic.SKSTYLE026.severity = warning
dotnet_diagnostic.SKSTYLE027.severity = warning
dotnet_diagnostic.SKSTYLE028.severity = warning
dotnet_diagnostic.SKSTYLE029.severity = warning
dotnet_diagnostic.SKSTYLE030.severity = warning
sharedkernel_style_allow_async_suffix_overrides = true
sharedkernel_style_allow_async_suffix_interface_implementations = true
sharedkernel_style_require_async_expression_lambdas = false
sharedkernel_style_justification_placeholders = <Pending>, Pending, TODO, TBD, FIXME, HACK, N/A, NA, None, Justification, Ignore, Ignored, ...
sharedkernel_style_empty_catch_comment_min_length = 10
sharedkernel_style_internals_visible_to_test_assemblies = *Tests, *.Tests.*, DynamicProxyGenAssembly2
```

Existing `SKSTYLE001`–`SKSTYLE010` descriptors default to `warning`. `SKSTYLE011` is disabled by default and becomes a warning when explicitly enabled. Repository `.editorconfig` can stage cleanup-heavy
adoption while the existing baseline is being retired.

`SKSTYLE004` follows the same staged rollout. The first pass excludes generated files,
files containing only partial top-level types, and a short list of production files that still carry
intentional grouped top-level types. Test files are included so extracted helpers move to their own
named files instead of becoming file-local helper types beside a test class.

`SKSTYLE008` is scoped to source types that directly or indirectly implement
`SharedKernel.Domain.IDomainEvent`. DTOs, read models, notification wrappers, and generic types that
only constrain `TDomainEvent` are not reported.

## Intentional diagnostic sample

```csharp
public sealed class TourLoader
{
    public async Task<string> LoadAsync(CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        return "VT-42";
    }
}
```

## Exceptions intentionally allowed by default

- overrides that must keep an inherited method name such as `ExecuteAsync`
- interface implementations that must keep an existing contract name such as `DisposeAsync`

## Package boundary

This package owns repository-wide style diagnostics. Keep optional technology rules such as Aspire,
EF Core, Dapper, Azure SDKs, browser tooling, and test-only rules in narrower capability packages.

## See Also

- [SharedKernel.Style.CodeFixes](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.CodeFixes/README.md)
- [SharedKernel.Aspire.Analyzers](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Aspire.Analyzers/README.md)
- `docs/CODING_GUIDELINES.md`

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Style.Analyzers`. C# namespace: `SharedKernel.Style.Analyzers`. Assembly/project identity: `SharedKernel.Style.Analyzers`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## SKSTYLE011

This section defines the library IO policy, whole-read diagnostic, and safe-code-fix assessment.
The rule lives in the existing
Style analyzer package; the diagnostic requires no IO analyzer package or runtime dependency.
Application adoption and input-size policy remain with each application.
See the [stream intake policy](../../../docs/stream-intake.md) for streaming, bounded buffering,
seekable spooling, memory-map decisions, and the optional `PandaBear.SharedKernel.IO` primitive.

### Policy and detection

Enable the rule only in production scopes where untrusted or potentially large input must have
an enforced size budget. It reports invocations of `System.IO.File.ReadAllText`, `ReadAllBytes`,
and their async variants, and `TextReader`/`StreamReader.ReadToEnd` and `ReadToEndAsync`.
Encoding and cancellation-token overloads are included. Aliases, static imports, conditional
calls, inherited methods, and virtual overrides use semantic method identity.

The warning asks the author to enforce a limit during reading or document an already bounded
source. Cancellation and asynchronous execution do not impose a size limit. A pre-read
`FileInfo.Length` or content-length check alone does not prove the bytes consumed remain bounded.
Choose bytes versus characters, the maximum accepted size, rejection behavior, cancellation,
and stream/temp-file ownership explicitly. The existing repository-tool
[`BoundedHttpContentReader`](../SharedKernel.Repositories.GitHub/BoundedHttpContentReader.cs)
illustrates checking the accumulated byte count while reading; it is not a new public API.

```ini
# Enable only the selected production import scope.
[src/**/Imports/*.cs]
dotnet_diagnostic.SKSTYLE011.severity = warning

# Keep test fixtures outside that rollout.
[tests/**/*.cs]
dotnet_diagnostic.SKSTYLE011.severity = none
```

```csharp
// Reported in an enabled production scope: allocation follows external input size.
var text = await reader.ReadToEndAsync(ct);
var bytes = File.ReadAllBytes(path);

// No whole-input diagnostic: bounded incremental buffer; still check actual read count.
var count = await stream.ReadAsync(buffer.AsMemory(), ct);
```

### Exclusions and limits

The rule is disabled unless the consumer enables it using standard diagnostic configuration.
Generated code is excluded. Test-only scopes use ordinary `.editorconfig` exclusions; there is
no assembly-name, filename, or test-framework heuristic that silently exempts production code.
Direct `StringReader` methods consume an existing string and are excluded. Incremental reads,
`ReadLine`, lazy `File.ReadLines`, unresolved/dynamic calls, method groups, and unrelated
same-named methods are outside this diagnostic.

This is a review rule, not a proof of missing validation. It does not trace stream construction,
interprocedural limits, runtime types, or prior copies into bounded buffers. A `StreamReader`
over a safely limited in-memory buffer can still be reported. Retain the existing implementation
and add a narrow standard suppression with evidence of its enforced bound, for example:

```csharp
[System.Diagnostics.CodeAnalysis.SuppressMessage("IO", "SKSTYLE011",
    Justification = "The input was copied with an enforced byte limit before this reader was created.")]
```

Do not suppress an unknown bound. Whole-input APIs in trusted configuration/tooling code may be
excluded by a reviewed file scope or justified suppression. The rule reports nothing until a
consumer deliberately enables it.

### Rule selection and code-fix decision

| Concern | Decision | Reason |
| --- | --- | --- |
| Async stream buffer overloads | Reuse SDK CA1835 | Already covers memory-based overload guidance. |
| Ignored partial-read counts | Reuse SDK CA2022 | Already covers unchecked `Read`/`ReadAsync` results. |
| Missing cancellation forwarding | Reuse SDK CA2016 | Already covers eligible token forwarding. |
| Disposable ownership | Reuse SDK CA2000 | Existing disposal analysis should remain enabled/configured. |
| Whole-input allocation in selected scopes | Add SKSTYLE011 | The rules above do not establish a size budget for whole-input materialization. |
| General synchronous IO in async methods | No additional diagnostic | Requires a separate scope and semantic review; changing to async still leaves unbounded allocation. |

For the chosen diagnostic, no mechanical rewrite can infer a correct size limit, unit, parser,
error contract, or ownership policy. Replacing a whole read with a truncated read loses data;
adding an arbitrary limit changes accepted input; replacing it with an async read leaves the
allocation unbounded. Regression tests enforce the no-code-fix decision by rejecting individual
and bulk actions for these invocations. There is no placeholder fix or
empty IO code-fix package. Existing style code fixes remain available for their own diagnostics.

Sources reviewed on 2026-10-21:

- [CA1835](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca1835), [CA2022](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca2022), [CA2016](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca2016), and [CA2000](https://learn.microsoft.com/en-us/dotnet/fundamentals/code-analysis/quality-rules/ca2000) define the existing SDK responsibilities above.
- [Meziantou.Analyzer](https://github.com/meziantou/Meziantou.Analyzer), [AsyncFixer](https://github.com/semihokur/AsyncFixer), [IDisposableAnalyzers](https://github.com/DotNetAnalyzers/IDisposableAnalyzers), and [ErrorProne.NET](https://github.com/SergeyTeplyakov/ErrorProne.NET) are research references for analyzer scope and conservative fixes, not dependencies or copied implementations.

## Governed literals

The opt-in catalog is [`GovernedLiterals.txt`](GovernedLiterals.txt), also packed under
`governance/` in this analyzer package. It contains governance metadata, not runtime constants.
No new package or dependency is introduced. Reference the existing owner package before replacing
literals: `PandaBear.SharedKernel.AspNetCore` owns `HostEnvironmentVariableNames`;
`PandaBear.SharedKernel.MalwareScanning.ClamAv` owns `ClamAvMalwareScannerConfigurationKeys`.
The host names are web-host integration values; Domain has no hosting dependency. Application
callers and policy remain in their application repository.

To adopt, copy the catalog to a consumer-owned location, review its owners and package prerequisites,
and pass it as an additional file. Use the exact basename `GovernedLiterals.txt`:

```xml
<ItemGroup>
  <AdditionalFiles Include="governance/GovernedLiterals.txt" />
</ItemGroup>
```

Each nonblank, noncomment line has three pipe-separated columns:
`literal|assembly simple name|fully.qualified.Type.Field`. Whitespace around columns is trimmed;
values and symbols are case-sensitive. Lines beginning with `#` are comments. The format has no
escaping for pipes or newlines. Multiple additional files with this basename are merged and must
remain unambiguous. No additional file means no governed-literal diagnostics. Invalid input emits
`SKSTYLE013` instead of silently skipping enforcement. Standard `.editorconfig` severity and narrow,
justified Roslyn suppressions apply; applications own their rollout and extra entries.

`SKSTYLE012` compares decoded ordinary, verbatim, escaped, and raw C# string literal tokens exactly.
It does not infer interpolated strings, concatenate consumer expressions, scan configuration formats
(JSON, YAML, shell, Markdown), or govern arbitrary routes, roles, claims, or test values. Generated
code and the exact canonical `const string` declaration in its registered assembly are exempt;
another field in the same type is not exempt. A symbol reference is allowed. The rule does not
prove repository-wide uniqueness and offers no automatic import or package-reference code fix.
SharedKernel passes its catalog only to production source projects; test data remains outside
that rollout.

`GovernedLiteralRepositoryTests` separately checks all packaged library projects in the solution, including
reusable testing packages and explicitly linked source. The build records evaluated compiler inputs,
resolved references, global usings, and conditional compilation symbols; excluded files, application
samples, benchmarks, and test data are outside the inventory. It uses Roslyn constant values,
so literal duplicates, concatenated duplicates, and redirected aliases across projects are checked.
Local `const string` declarations with governed values are also rejected; compatibility exceptions
apply only to named fields. Generated-code attributes on enclosing types or methods exempt nested
declarations as well.
Every registered canonical field must exist exactly once with its registered value.
The guard is an explicit test, so test runs that build only selected projects skip it. Whenever a
project changes, repository quality builds the whole solution and runs it with `--explicit only`. Unresolved
string constants fail closed. Test projects and generated declarations are excluded. Unregistered values
remain unrestricted. Run the guard with:

```sh
dotnet build SharedKernel.slnx -c Release --no-restore
dotnet test --project tests/SharedKernel.Style.Analyzers.Tests.Unit/SharedKernel.Style.Analyzers.Tests.Unit.csproj -c Release --no-build --no-restore --explicit only
```

A reviewed compatibility exception adds a fourth nonempty justification column to a row naming
the exact exception field and assembly, using the same literal as its canonical row. This permits
that field in the uniqueness guard; it does not create another canonical replacement or exempt
a direct literal from `SKSTYLE012`. Prefer a redirected alias for a published API compatibility
exception. Stale exceptions fail the guard. The library currently needs no compatibility exceptions;
fixtures cover documented aliases and reject missing justifications. Consumers can reuse this
catalog contract and the guard test pattern, while owning their own compilation inventory and
application exceptions.

## SKSTYLE014

Replace direct `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `DateTimeOffset.Now` and
`DateTimeOffset.UtcNow` reads with an injected or passed `TimeProvider`. Construction, parsing and stored values
are unaffected. Aliases, qualified names and static imports are resolved semantically; generated code is excluded.
Use `TimeProvider.System` at an intentional system-clock boundary; pass a controlled provider into behavior that
needs deterministic time. The Npgsql event-sourcing provider accepts it through its existing options object.

The code fix uses exactly one accessible, non-nullable in-scope provider local, parameter, field or readable property,
including derived provider types. It preserves `DateTimeOffset` via `GetUtcNow()`/`GetLocalNow()` and UTC `DateTime`
via `GetUtcNow().UtcDateTime`, and checks that the edited project compiles. Missing or ambiguous providers receive
no fix. Local `DateTime.Now`/`Today` conversions require a deliberate timezone and `DateTime.Kind` policy, so those
remain diagnostic-only. Fix All is not offered for provider selection.

## SKSTYLE028

A `Task.Delay` or `Thread.Sleep` that takes no `TimeProvider` waits on the system clock, so a test of the code can only
wait as long as the code does. Pass the injected `TimeProvider` to the `Task.Delay(TimeSpan, TimeProvider)` or
`Task.Delay(TimeSpan, TimeProvider, CancellationToken)` overload, which a fake provider advances, and await it instead of
blocking a thread in `Thread.Sleep`, which has no provider overload. Use `TimeProvider.System` where the system clock is the
intended boundary, the same way `SKSTYLE014` treats clock reads.

```csharp
await Task.Delay(PollInterval, ct);                // reported
await Task.Delay(PollInterval, _timeProvider, ct); // compliant
```

Reported: calls of the other `Task.Delay` overloads, with an `int` or a `TimeSpan` duration and with or without a token, and
of `Thread.Sleep`, including the interval of a poll loop and the timeout passed to `Task.WhenAny`, and method groups such
as `delay ?? Task.Delay` that are called later through a delegate.

Not reported:

- an infinite wait that ends through cancellation: `Timeout.Infinite`, the constant `-1`, or `Timeout.InfiniteTimeSpan`,
  as in `await Task.Delay(Timeout.InfiniteTimeSpan, ct)`, which `SKTEST026` allows too;
- test code: a compilation that references a test framework (xUnit's `FactAttribute`, NUnit's `TestAttribute`, MSTest's
  `TestMethodAttribute`, or TUnit's `TestAttribute`) is not checked, because `SKTEST026` judges delays there by test class
  and lets a test double simulate a slow dependency;
- types of the same name outside `System.Threading.Tasks` and `System.Threading`, and generated code.

`SharedKernel.Style.CodeFixes` offers "Pass the in-scope TimeProvider" for a `Task.Delay` call when exactly one accessible,
non-nullable provider local, parameter, field, or readable property is in scope, as for `SKSTYLE014`. It inserts the provider
before the token and turns a millisecond count into `TimeSpan.FromMilliseconds(...)`, because only the `TimeSpan` overloads
take a provider. No fix is offered for `Thread.Sleep`, whose caller must become asynchronous, for a method group, or for
named arguments; the edited project must compile. Fix All is not offered.

## SKSTYLE015

Disabled by default. Enable it for scopes whose `JsonSerializerContext` types deserialize external API payloads, so
property-name casing drift between the payload and generated DTOs cannot break reads:

```ini
[tools/**/*Api*JsonContext.cs]
dotnet_diagnostic.SKSTYLE015.severity = warning
```

A context passes when its `[JsonSourceGenerationOptions]` sets `PropertyNameCaseInsensitive = true` or uses
`JsonSerializerDefaults.Web`. Contexts for local, intentionally case-sensitive contracts stay out of the enabled scope,
or use a normal diagnostic suppression. The code fix adds the attribute, adds the named argument, or flips an explicit
`false`, preserving every other option. Fix All is not offered. The fix never adds runtime reflection.

## SKSTYLE016

A file that declares exactly one top-level type must be named after it: `Result.cs` for `Result`, and `Result{T}.cs` for
`Result<T>`, so a generic type and its non-generic sibling never share a path. Type-name suffixes that repeat arity are
reported separately by `SKSTYLE005`. Partial types, files with several top-level types (`SKSTYLE004`), nested types, files without a
path, and generated files are not checked. Types that share a name across namespaces and must share a folder may put the
leading part of their namespace, without dots, before the type name: `SharedKernelDomainTestTraits.cs` for
`SharedKernel.Domain.Tests.TestTraits`. The code fix renames the file in place and is not offered when the target name is
taken.

## SKSTYLE017

`CS1591` covers externally visible types and members. `SKSTYLE017` extends the same requirement to the internal surface:
types, methods, constructors, properties, fields, enum members, and events that are internal, or public inside an internal
type. Private members are not checked. Any XML documentation comment satisfies the rule, including `<inheritdoc />`. A
property synthesized from a positional record parameter is documented by the matching `<param name="...">` element on the
record, and a partial type or method is documented when any part is. xunit test methods (any method with an attribute deriving from `Xunit.FactAttribute`, including `[Theory]`) are never required to be documented. Overrides, explicit interface implementations,
indexers, accessors, compiler-generated members, and generated code are not checked. Enable both rules everywhere through
`.editorconfig`:

```ini
[*.cs]
dotnet_diagnostic.CS1591.severity = warning
dotnet_diagnostic.SKSTYLE017.severity = warning
```

Set `sharedkernel_style_document_public_members = true` for a scope to make the rule also cover public members, for example
test projects where `CS1591` is switched off so that test methods can be skipped:

```ini
[tests/**.cs]
dotnet_diagnostic.CS1591.severity = none
sharedkernel_style_document_public_members = true
```

A repository with a large backlog can stage the rollout per scope with `suggestion` severity, an owner, and a removal
condition; do not use `none` in production projects.

## SKSTYLE018

A non-private method, constructor, or operator that has an XML documentation comment must list each exception it throws
directly in an `<exception cref="...">` tag. Detected throws are `throw new X(...)`, throw expressions, and static
`Exception.ThrowIf*` helpers on exception types (`ArgumentNullException.ThrowIfNull`, `ObjectDisposedException.ThrowIf`,
`ArgumentOutOfRangeException.ThrowIfNegative`, and similar). A tag naming the thrown type or any base type satisfies the rule. One
diagnostic is reported per missing exception type.

Not reported: throws handled by an enclosing `try` with a matching `catch` that is unfiltered or whose filter is a pure type test of the caught variable (`when (e is IOException or JsonException)`), rethrows (`throw;`), throws inside lambdas
and local functions, throws of a value statically typed as plain `Exception`, overrides, explicit interface implementations,
accessors, members documented with `<inheritdoc />`, and generated code. Members without any documentation comment are left to
`CS1591` and `SKSTYLE017`. Exceptions thrown by callees are not traced. The rule has no code fix; add the tag by hand.

```ini
[*.cs]
dotnet_diagnostic.SKSTYLE018.severity = warning
```

## SKSTYLE019

An initialized `Result<T>` can use `Map` when a nearby guard only
propagates `IsFailure` through the typed `ConvertError`, and the
success path wraps a pure projection in `Result.Ok`. A direct value
read or a single ordinary `var` alias is supported. Resource declarations
with `using` or `await using` keep their explicit disposal. The rule
checks the canonical Results symbols and requires the same synchronous
Map result type before offering the fix.

The initializer must use a known Results factory, directly or on both
branches of a conditional. Ok, Created and Accepted all map to Ok,
matching the original terminal factory. Valid failures preserve their
status and error. Leave an opaque or default source explicit.
`default(Result<T>)` can reach the old Value read and throw.

The fix leaves surrounding code and evaluation order in place.
It declines projections containing arbitrary calls, property access,
side effects, by-ref captures or await. Built-in arithmetic must use
numeric operands and a numeric result. Comments and directives on the
statements need manual review. Enable it where the smaller chain
clarifies the success step. The code fix supports Fix All for disjoint
verified guards.

```ini
[*.cs]
dotnet_diagnostic.SKSTYLE019.severity = suggestion
```

### SKSTYLE020

Opt into nesting-weighted cognitive complexity for selected C# files. The diagnostic points to a routine, supplies contributing decision locations, and fires when the score exceeds the threshold (default 15).

```ini
[*.cs]
dotnet_diagnostic.SKSTYLE020.severity = suggestion
dotnet_code_quality.SKSTYLE020.threshold = 15
```

The code-metrics .NET tool uses the same calculation. Each if, loop, switch statement or expression, catch and ternary costs one plus its nesting depth. Else-if continues at the previous if's depth. A final else costs one. Switch arms, patterns, boolean operators and recursion add no points under this convention. The calculation excludes nested local functions and lambdas.

## SKSTYLE021

A function that returns `Task`, `Task<T>`, `ValueTask`, or `ValueTask<T>` and gets that task from another call must be
`async` and await it. A function that returns the task directly is missing from exception stack traces, throws
synchronously instead of through the returned task, and leaves its `using` and `try` scopes before the task completes,
so a resource is disposed or a `catch` is skipped while the operation still runs.

```csharp
public Task<bool> Retry(Guid id, CancellationToken ct) => inner.Retry(id, ct);              // reported
public async Task<bool> Retry(Guid id, CancellationToken ct) => await inner.Retry(id, ct);  // compliant
```

Reported: methods, local functions, block-bodied lambdas, and anonymous methods, including overrides, interface
implementations, entry points, and test methods, when at least one returned expression is

- an invocation, including `Task.WhenAll`, `Task.WhenAny`, `Task.Run`, `Task.Delay`, a delegate call, and `x?.Call()`;
- a local variable assigned from such an invocation in the same function;
- `new ValueTask(task)` or `new ValueTask<T>(task)` around such an invocation; or
- a conditional, switch, or `??` expression with such an operand.

Not reported:

- a function whose every return is a completed or stored task: `Task.CompletedTask`, `ValueTask.CompletedTask`,
  `FromResult`, `FromException`, `FromCanceled`, `default`, `new ValueTask()`, `new ValueTask<T>(value)`, a field,
  property, parameter, or element such as `source.Task`, a local that no invocation in the function assigned, `new Task(...)`,
  `null`, or a `throw`. Such a function is synchronous by design, and `async` would add `CS1998`;
- a function without a body (abstract, extern, interface, or partial definition), properties, and operators;
- a function that cannot be `async` or cannot await at the return: a `ref`, `out`, `in`, pointer, or `ref struct`
  parameter, an instance method of a `ref struct`, `[MethodImpl(MethodImplOptions.Synchronized)]`, an `unsafe` context, or
  any return, pending or not, inside `lock`, `fixed`, or `unsafe`, or in the scope of a `using` statement or declaration of
  `ExecutionContext.SuppressFlow()`, which must be undone on the thread that called it;
- a call to a method whose declared return type is a type parameter, such as `Value<Task<int>>()` or
  `Interlocked.Exchange(ref task, null)`: the method hands the task over as a value. A delegate call is still reported;
- an override of the array-based `Stream.ReadAsync` or `Stream.WriteAsync` that returns the same overload of another
  stream. Awaiting it raises `CA1835`, and the `Memory` overload that `CA1835` asks for runs a different method of the
  inner stream than the caller chose;
- a lambda converted to an expression tree, and a lambda passed for a delegate whose return type is a type parameter,
  such as `Select(x => Load(x))` or `new Lazy<Task<T>>(() => Load())`, where the task is a value and not the callee's contract;
- expression-bodied lambdas such as `() => store.Load(ct)`, unless `sharedkernel_style_require_async_expression_lambdas = true`
  is set. They are inline adapters with no scope of their own, and they are the most frequent shape in tests;
- other awaitable return types such as `IAsyncEnumerable<T>`, and generated code.

The code fix adds `async`, awaits each returned task, and rewrites completed tasks in the same function:
`return Task.CompletedTask;` becomes `return;` and `return Task.FromResult(value);` becomes `return value;`. A returned
`Task` or `ValueTask` becomes `await call;`, followed by `return;` where more statements follow. A conditional or switch
expression is awaited as a whole, or branch by branch when a `Task<T>` branch is a completed task or a `throw`. A
`ValueTask<T>` conditional or switch is always awaited branch by branch, because `CA2012` requires each `ValueTask` to
be awaited directly. Where `CA2007` is reported for the file, each added await ends in `.ConfigureAwait(false)`. No fix
is offered when a returned task can be `null`, or for a `ValueTask` (without a result) conditional or switch, which
needs an `if` statement written by hand. Fix All is supported.

The rewrite changes behavior in two ways that need review. An exception the function threw before returning the task,
such as a failed argument check, now faults the returned task instead of reaching the caller synchronously; a caller that
awaits sees no difference. A task returned from inside `try` or `using` is now awaited there, so the `catch` handles its
failure and the resource is disposed after it completes. Keep a synchronous wrapper that must throw before any
asynchronous work only with a rule exemption on that member, from the `PandaBear.SharedKernel.CodeAnalysis` package. It
also covers the local functions and lambdas declared inside the member, and on a type it covers the type's members:

```csharp
[RuleExemption("SKSTYLE021", "Callers rely on the synchronous ArgumentNullException before the upload starts.")]
```

The rule ignores an exemption whose reason is empty or white space, and [SKSTYLE029](#skstyle029) reports it.

```ini
[*.cs]
dotnet_diagnostic.SKSTYLE021.severity = warning
# Also report () => Load(ct); the default is false.
sharedkernel_style_require_async_expression_lambdas = true
```

No maintained analyzer package was adopted for this rule. `Meziantou.Analyzer` `MA0214`
([documentation](https://github.com/meziantou/Meziantou.Analyzer/blob/main/docs/Rules/MA0214.md), reviewed on 2026-12-08)
is the closest existing rule; it is disabled by default and does not report a return inside `try`, `using`, or `lock`,
where awaiting changes behavior the most. It is a research reference, not a dependency.

## SKSTYLE022

A concrete class, record, or struct that implements `SharedKernel.Messaging.IntegrationEvents.IIntegrationEvent`,
directly or through a base type or another interface, must have a name that ends with `IntegrationEvent`. The suffix
tells the contract that crosses a service boundary apart from domain events (`SKSTYLE008`) and other messages. The
diagnostic points at the type name.

```csharp
public sealed record OrderPlaced(Guid OrderId) : IIntegrationEvent;                  // reported when enabled
public sealed record OrderPlacedIntegrationEvent(Guid OrderId) : IIntegrationEvent;  // compliant
```

Not reported: abstract types and interfaces, which are not events themselves; nested types; generic types that only
constrain a type parameter to `IIntegrationEvent`; types in a compilation that does not reference
`SharedKernel.Messaging.IntegrationEvents`; generated code; and partial types with a declaration in a generated file
(an `<auto-generated>` header or a `.g.cs`, `.generated.cs` or `.designer.cs` name), because a generator such as protoc
names a Protobuf message class after the message in the `.proto` contract.

The rule is disabled by default. Enable it where the repository names its own events:

```ini
[*.cs]
dotnet_diagnostic.SKSTYLE022.severity = warning
```

`SharedKernel.Style.CodeFixes` offers "Rename to '...'": it appends `IntegrationEvent`, replacing a trailing `Event`
(`OrderPlacedEvent` becomes `OrderPlacedIntegrationEvent`), and updates every reference in the solution. It is not
offered when the namespace already holds a type with the new name. Fix All is not offered.

## Justification rules

`SKSTYLE023` to `SKSTYLE026` and `SKSTYLE029` make every deliberate exception explain itself in the code, where a reviewer
sees it. They share one placeholder list: a justification that equals an entry, ignoring case, white space, and a trailing `.`, `:`, or
`!`, explains nothing and is reported. The default list is `<Pending>`, `Pending`, `TODO`, `TBD`, `FIXME`, `HACK`, `N/A`,
`NA`, `None`, `Justification`, `Ignore`, `Ignored`, and `...`. Setting the key replaces the whole list; entries are
separated by commas, because `.editorconfig` reads a `;` as the start of a comment:

```ini
[*.cs]
sharedkernel_style_justification_placeholders = <Pending>, TODO, TBD, FIXME, Reviewed
sharedkernel_style_empty_catch_comment_min_length = 10
```

Prefer recognizing a legitimate case in the analyzer over a suppression. When a SharedKernel rule reports a pattern that is
correct by design, change the rule so it recognizes that pattern structurally, and keep suppressions for the cases that
cannot be told apart from a mistake by their shape. For SharedKernel's own rules that read it, mark such a declaration with
`[RuleExemption("<rule>", "<reason>")]` from `PandaBear.SharedKernel.CodeAnalysis` instead of a suppression; see
[SKSTYLE029](#skstyle029).

### Code fixes

| Rule | Fix | Why |
| --- | --- | --- |
| `SKSTYLE023` | None | Only a person knows why an exception may be ignored; inserted text would be a placeholder. |
| `SKSTYLE024` | None | The same: a generated justification is a placeholder, which the rule rejects. |
| `SKSTYLE025` | None | The same. |
| `SKSTYLE026` | Add the matching restore; or replace the pragma with `[SuppressMessage]` on its member | See [SKSTYLE026](#skstyle026). |
| `SKSTYLE027` | Declare a `dynamic` local with its static type | See [SKSTYLE027](#skstyle027). |
| `SKSTYLE029` | None | Only a person knows why a declaration is exempt; inserted text would be a placeholder. |

## SKSTYLE023

A `catch` block without statements discards the exception. The block must hold a comment that says why that is correct,
with or without an exception filter. A comment after the closing brace on the same line counts too. All comments in and
right after the block are read together; their text, without `//` or `/* */`, must be at least
`sharedkernel_style_empty_catch_comment_min_length` characters long (default 10) and must not be a placeholder.

```csharp
catch (IOException) { }                                                   // reported
catch (IOException) { /* ignored */ }                                     // reported: placeholder
catch (IOException)
{
    // The file may already be gone; deleting it is best effort.        // compliant
}
```

A block with a statement, such as `throw;` or a log call, is not checked. Generated code is excluded.

## SKSTYLE024

A `SuppressMessage` or `UnconditionalSuppressMessage` attribute from `System.Diagnostics.CodeAnalysis` must set
`Justification` to a text that explains why the diagnostic does not apply. Missing, `null`, empty, and white-space
justifications and placeholders are reported. A constant or a constant expression is read through its value, so
`Justification = Reasons.Boundary` is checked against the text of `Reasons.Boundary`. Assembly-level attributes, such as
those in `GlobalSuppressions.cs`, are checked like the others. The diagnostic names the suppressed rule.

The rule recognizes the attribute by its name, `SuppressMessage[Attribute]` or `UnconditionalSuppressMessage[Attribute]`,
or by a `using` alias in the same file, and then confirms the type through the semantic model. An alias declared as a
`global using` in another file is not followed.

Use a suppression only when the analyzer cannot tell the legitimate case from a mistake. `SKTEST025` relies on this rule:
a deliberate unconditional test skip is justified by a `[SuppressMessage("Testing", "SKTEST025", Justification = "...")]`
on the test method.

## SKSTYLE025

A `#pragma warning disable` directive must end with a `//` comment on the same line that explains why the warning does
not apply. An empty comment and a placeholder are reported; a comment on the line above does not count. `restore`
directives need no comment.

```csharp
#pragma warning disable CA1308                                                     // reported
#pragma warning disable CA1308 // Media types are compared in their canonical lower case.  // compliant
```

## SKSTYLE026

A `#pragma warning disable` inside a file's code must be followed by a `#pragma warning restore` for each code it disables,
so the suppression covers only the code that needs it. A `restore` without codes restores everything; codes match
without regard to case, and a bare number is the compiler warning `CS` code (`1591` is `CS1591`). A `disable` placed
before the file's first namespace, type, or top-level statement, for example under the `using` directives, is a deliberate
whole-file scope and is not reported.

The code fixes act on the statement or member declaration that starts right after the directive, which is the code the
directive was written for:

- "Add '#pragma warning restore ...'" inserts the restore after that statement or member, with the codes that are still
  disabled and the directive's indentation. Warnings that the open-ended pragma used to hide later in the file appear
  again, which is the point. It is not offered when no statement or member follows the directive, for example before a
  closing brace.
- "Replace the pragma with [SuppressMessage] on the member" removes the directive and puts one
  `[SuppressMessage("<category>", "<id>", Justification = "<the pragma's comment>")]` per code on the enclosing type member.
  It is offered only when every code of the directive is still disabled, the directive has a comment that `SKSTYLE025`
  accepts, the codes are analyzer diagnostics (a compiler `CS` warning cannot be suppressed by an attribute), and an
  analyzer loaded in the project declares each code, which supplies the category. The attribute uses the short name when
  `System.Diagnostics.CodeAnalysis` is imported.

No fix converts a `SuppressMessage` back to a pragma: no diagnostic reports a justified attribute, and the code-fix packages
hold no refactorings.

## SKSTYLE029

`SharedKernel.CodeAnalysis.RuleExemptionAttribute`, from the `PandaBear.SharedKernel.CodeAnalysis` package, exempts one
type or member, and the code declared inside it, from one SharedKernel rule:

```csharp
using SharedKernel.CodeAnalysis;

[RuleExemption("SKSTYLE021", "The double must throw synchronously to model a cache that fails before it returns a task.")]
public Task RemoveAsync(string key, CancellationToken token) => ...;
```

Unlike `#pragma warning disable` or `[SuppressMessage]`, the exemption is read by the rule itself, so the rule can require a
reason and refuse to be silenced by an empty one. It cannot be applied to an assembly or a module. Only these rules read it:

| Rule | Exempted declaration |
| --- | --- |
| `SKSTYLE021` | The method, or the type that contains it, whose returned task is not awaited. |
| `SKMED001` | The request or stream request type without a handler. |
| `SKMED020` | The pipeline behavior type with an unsupported number of type parameters. |

`SKSTYLE029` reports an exemption whose rule identifier is empty or white space, names a rule that does not read
exemptions (such as `CA1031` or `SKSTYLE009`, which would ignore it), or whose reason is missing, empty, white space, or a
placeholder from the shared list. The rule identifier is compared without regard to case or surrounding white space, and
constants are read through their values. Prefer changing a rule so it recognizes a legitimate shape; an exemption is for
the cases that only a reason can justify.

## SKSTYLE030

An assembly may let only its test assemblies see its internals. A grant to another library, a tool or a host is a hidden contract
between separately versioned assemblies: the two packages must ship matching versions, and the shared members bypass the public API
baselines. The rule reads the assembly's `InternalsVisibleToAttribute` instances once per compilation, so it catches both forms:

```xml
<InternalsVisibleTo Include="Sample.Infrastructure" />                              <!-- reported, without a location -->
<InternalsVisibleTo Include="Sample.Domain.Tests" />                                <!-- compliant -->
```

```csharp
[assembly: InternalsVisibleTo("Sample.Api")]                                        // reported at the attribute
[assembly: InternalsVisibleTo("Sample.Tests, PublicKey=0024000004800000...")]      // compliant: the key is ignored
```

The SDK writes `InternalsVisibleTo` items to a generated file, so their diagnostic has no location and names the granting and the
granted assembly. A target is a test assembly when its name, without a `, PublicKey=...` suffix, matches a pattern. `*` stands for
any run of characters, and case counts, so `Sample.Contests` is not a test assembly. The default patterns are:

| Pattern | Matches |
| --- | --- |
| `*Tests` | `Sample.Tests`, `Sample.UnitTests`, `Sample.GeneratorTests`, `Sample.ArchitectureTests` |
| `*.Tests.*` | `Sample.Tests.Unit`, `Sample.Tests.Integration`, `Sample.Tests.Component` |
| `DynamicProxyGenAssembly2` | The proxy assembly that Castle DynamicProxy, used by Moq and NSubstitute, emits to mock internal types |

Test-support libraries such as `Sample.Testing` and test hosts are not test assemblies by default: a packed `*.Testing` library is
versioned like any other. A repository with other test names sets
`sharedkernel_style_internals_visible_to_test_assemblies` to its comma-separated patterns, which replace the default list,
so keep the defaults it still needs. A `;` starts a comment in an analyzer config file and cuts the list short:

```ini
[*]
sharedkernel_style_internals_visible_to_test_assemblies = *Tests, *.Tests.*, DynamicProxyGenAssembly2, Sample.TestHost
```

Fix a reported grant instead of widening the list: publish a documented API of the owning package, move the code to its only
user, or link a small internal source file into both projects with `<Compile Include="..." Link="..." />`. There is no code fix,
because the choice depends on what the other assembly uses.

## SKSTYLE027

Every written use of the `dynamic` type is reported: locals, parameters, fields, properties, return types, casts, and type
arguments. `dynamic` moves binding to run time, so a misspelled member or an unexpected overload fails only when the code
runs, and the runtime binder needs reflection that trimming and NativeAOT cannot keep. A local inferred with `var` from a
dynamic expression is covered by the `dynamic` written at its source.

The code fix declares a `dynamic` local with the static type of its initializer, for example `int count = 1;`. It is
offered only when the local is only assigned values of that type and passed by value as an argument, each call it is passed
to keeps its result's meaning (the result is discarded, awaited as a statement, assigned to an explicitly typed local, or
the call creates an object), the rewritten document compiles, and each call binds to one of the overloads the runtime binder
could have chosen. When a call has several candidate overloads, the static type must also be the value's run-time type: a
non-nullable value type, or a sealed type whose assigned values are new objects or non-null literals. Parameters, fields,
properties, and return types are part of a contract and get no fix.
