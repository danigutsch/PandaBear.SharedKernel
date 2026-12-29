# SharedKernel.Testing.Analyzers

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Analyzer project for repository-wide test conventions.

## Purpose

This Roslyn component reports diagnostics for rules that only make sense in test code and in libraries that declare
test assertions. Do not apply it to regular production projects.

## Diagnostics

| ID | Default severity | Purpose |
| --- | --- | --- |
| `SKTEST001` | Warning | xUnit test methods should not use local `#pragma warning disable`/`restore` directives. |
| `SKTEST002` | Warning | xUnit test methods should follow the repository underscore naming convention. |
| `SKTEST003` | Warning | xUnit test methods should include configured required trait metadata. |
| `SKTEST004` | Warning | xUnit tests should not hide helper declarations inside test classes or test methods. |
| `SKTEST005` | Warning | Serial xUnit collection definitions should declare a justification. |
| `SKTEST006` | Warning | Test code should use repository assertion wrappers instead of direct xUnit assertions. Static classes that declare `Should*` extension methods are the wrappers and may call `Xunit.Assert`. |
| `SKTEST007` | Warning | Complete explicit Arrange/Act/Assert marker sets in xUnit test methods should stay ordered. |
| `SKTEST008` | Warning | xUnit test methods should not use manual `try`/`catch`/`finally` control flow. |
| `SKTEST009` | Warning | xUnit trait metadata should use canonical constants when they exist. |
| `SKTEST011` | Info | Inline adjacent one-use assertion lambdas when overload binding is unchanged. |
| `SKTEST012` | Warning | Use uniqueness assertions instead of assertion-like LINQ Single calls. |
| `SKTEST013` | Warning | Use semantic assertions or named values instead of parenthesized assertion receivers. |
| `SKTEST014` | Warning | Prevent conditional access from silently skipping ShouldBe assertions. |
| `SKTEST015` | Warning | Use the specialized Playwright wrapper for default string title assertions. |
| `SKTEST010` | Warning | Compare test activity source instances by identity. |
| `SKTEST016` | Warning | Construct explicitly named SUTs in Arrange. |
| `SKTEST018` | Info | Every xUnit test declares exactly one valid test scope. |
| `SKTEST020` | Warning | Wait for a page address with `ExpectPath`, not Playwright's `WaitForURLAsync`. |
| `SKTEST021` | Warning | Entries of `sharedkernel_testing_additional_allowed_segments` must be new letter-and-digit words. |
| `SKTEST022` | Warning | Capture test output with `InvariantStringWriter` or an explicit `NewLine`, not a `StringWriter` with the platform line ending. |
| `SKTEST023` | Disabled; opt-in warning | Move direct dependency injection operations out of xUnit test bodies and into typed fixtures. |
| `SKTEST024` | Disabled; opt-in warning | Wait for an observable browser condition or event instead of a fixed Playwright delay. |
| `SKTEST017` | Disabled; opt-in warning | Give every public `Should*` assertion an overload that takes `userMessage`. |
| `SKTEST025` | Warning | Skip a test or data row only under a condition (`SkipUnless`/`SkipWhen`). |
| `SKTEST026` | Warning | Wait for a condition instead of a fixed `Thread.Sleep` or `Task.Delay` in a test class. |
| `SKTEST027` | Disabled; opt-in warning | Mark the Act phase of each xUnit test with `// Act` or `// Act, Assert`. |
| `SKTEST028` | Warning | Set an environment variable in a disposable scope that restores it. |
| `SKTEST029` | Warning | Share an exported key or bytes, not a static key or hash object. |

See [test assertion conventions](../../../docs/TEST_GUIDELINES.md) for migrations, exception-testing
exemptions, and the supported code-fix boundaries.

### SKTEST001

Repository testing rules discourage local pragma warning suppressions inside xUnit test methods; prefer analyzer-compliant test code or broader justified suppression scopes when unavoidable.

Message: `Test method '{0}' should not use '#pragma warning {1}' directives`

### SKTEST002

Repository testing rules require xUnit test methods to use descriptive underscore-separated names such as 'Creates_a_tour_when_the_request_is_valid'.

Message: `xUnit test method '{0}' should follow the underscore naming convention{1}`

### SKTEST003

Repository testing rules can require xUnit trait metadata through the sharedkernel_testing_required_traits .editorconfig key so MTP trait filters remain reliable.

Message: `xUnit test method '{0}' should include trait '{1}' with value '{2}' configured by sharedkernel_testing_required_traits`

### SKTEST004

Repository testing rules keep test behavior visible by requiring helper methods, nested helper types, and local helper functions to live outside xUnit test classes and methods.

Message: `xUnit test helper '{0}' should be kept visible in the test body or moved to a dedicated helper type`

### SKTEST005

Repository testing rules require collection definitions with DisableParallelization = true to explain why serial execution is necessary.

Message: `Serial xUnit collection '{0}' should declare a non-empty SerialTestJustification attribute`

### SKTEST006

Repository testing rules require assertion calls to go through SharedKernel.Testing.Assertions so test diagnostics and nullability behavior stay consistent.

Message: `Use SharedKernel.Testing.Assertions instead of direct xUnit assertion '{0}'`

### SKTEST007

Repository testing rules allow tests without Arrange/Act/Assert comments, but a complete explicit marker set should appear as Arrange, Act, and Assert in that order when used.

Message: `xUnit test method '{0}' has out-of-order Arrange/Act/Assert markers`

### SKTEST008

Repository testing rules discourage manual try/catch/finally control flow inside xUnit test methods because it can hide Arrange/Act/Assert behavior and cleanup plumbing.

Message: `xUnit test method '{0}' should move try/catch/finally control flow to a fixture, disposable helper, or dedicated helper type`

### SKTEST009

Repository testing rules keep trait filters stable by requiring canonical constants when they exist for a trait name or value.

Message: `xUnit trait literal '{0}' should use '{1}'`

### SKTEST012

Use uniqueness assertions instead of assertion-like LINQ Single calls.

Message: `Use ShouldHaveSingleItem instead of LINQ Single`

### SKTEST013

Use semantic assertions or named values instead of parenthesized assertion receivers.

Message: `Use a semantic assertion or name the parenthesized assertion target`

### SKTEST014

Prevent conditional access from silently skipping ShouldBe assertions.

Message: `Assert the nullable receiver explicitly before calling {0}`

### SKTEST015

Use the specialized Playwright wrapper for default string title assertions.

Message: `Use ShouldHaveTitle instead of direct Playwright title assertions`

## Configuration

Use `.editorconfig` to tune analyzer behavior:

```ini
dotnet_diagnostic.SKTEST001.severity = warning
dotnet_diagnostic.SKTEST002.severity = warning
dotnet_diagnostic.SKTEST003.severity = warning
dotnet_diagnostic.SKTEST004.severity = warning
dotnet_diagnostic.SKTEST005.severity = warning
dotnet_diagnostic.SKTEST006.severity = warning
dotnet_diagnostic.SKTEST007.severity = warning
dotnet_diagnostic.SKTEST008.severity = warning
dotnet_diagnostic.SKTEST009.severity = warning
dotnet_diagnostic.SKTEST011.severity = suggestion
dotnet_diagnostic.SKTEST025.severity = warning
dotnet_diagnostic.SKTEST026.severity = warning
dotnet_diagnostic.SKTEST028.severity = warning
sharedkernel_testing_required_traits = Category=Smoke, Scope=Integration
sharedkernel_testing_strict_test_method_casing = false

[tests/**.cs]
sharedkernel_testing_additional_allowed_segments = Errors, IntegrationEvent, BFF
```

`SKTEST007` is intentionally opt-in by syntax: it only checks methods that already contain a single
complete Arrange/Act/Assert marker set in line comments, with optional whitespace after `//`.
Tests without that exact marker set are not reported.
Repeated markers are not reported because multi-act tests often need local judgment before restructuring.

`SKTEST008` is intentionally syntax-bound: it reports `try` statements inside xUnit test methods. It
does not report production code or non-test helper methods.

`SKTEST009` is conservative: it reports string literals in `Trait` attributes only when exactly one
matching constant can be identified from `SharedKernel.Testing` trait constants or a project-local
`TestTraits` type in the current namespace chain.

When `SharedKernel.Testing.TestScopeAttribute` is referenced, `SKTEST009` treats the typed attribute as the canonical form of a
literal `[Trait("Scope", "<value>")]` with a `TestScope` value and offers to replace the whole attribute. Constants and
values outside the `TestScope` set keep the normal constant advice.

Keep existing `SKTEST001`–`SKTEST009` diagnostics at `warning`; repository warning-as-error settings make violations fail
the build without changing analyzer descriptor severity.

`sharedkernel_testing_strict_test_method_casing` defaults to `true` and requires sentence-style
underscore names like `Creates_a_tour_when_the_request_is_valid`: after the first segment, every segment is lowercase
letters and digits unless it is a listed segment. Set it to `false` only for temporary migration windows.

### Listed segments

A segment matches a listed entry when it equals the entry ignoring case, as a whole segment between underscores, never
as a substring: `ai` in `Opens_the_main_page` is untouched, while `Calls_the_ai` must be written `Calls_the_AI`. A
matching segment must use the listed spelling, and the message names each correction, for example
`write 'json' as 'JSON'`. The `SKTEST002` rename fix applies the listed spelling. The one exception is an entry that is
a capitalised plain word, such as `Task` or a configured `Errors`: its lowercase form is an ordinary English word and
stays allowed. The first segment may also capitalise an entry that starts in lower case, such as `XUnit`.

The built-in entries are always on and cannot be removed. They are widely used acronyms, protocols and formats, and
public .NET, ASP.NET Core and test framework type names. Each concept has one spelling: acronyms are upper case and type
names keep their declared casing:

`AI`, `API`, `AsyncAPI`, `CORS`, `CSP`, `CSS`, `CSV`, `CancellationToken`, `ClaimsPrincipal`, `DTO`,
`DataAnnotationsValidator`, `DateOnly`, `DateTime`, `DbContext`, `EF`, `ETag`, `EditContext`, `GUID`, `HTML`, `HTTP`,
`HTTP2`, `HttpClient`, `HttpContext`, `HttpRequest`, `HttpResponse`, `HttpStatusCode`, `ID`, `IDs`, `IQueryable`, `JSON`,
`JWT`, `NavLink`, `NavLinks`, `NavMenu`, `OAuth`, `OIDC`, `OpenApi`, `PDF`, `ProblemDetails`, `QuickGrid`, `SKTEST`
(and diagnostic IDs such as `SKTEST004`), `SQL`, `Task`, `TimeOnly`, `TimeSpan`, `URI`, `URL`, `UI`, `UTC`,
`ValidationMessage`, `ValueTask`, `XML`, and `xUnit`.

`Json` and `Guid` are reported; write `JSON` and `GUID`.

### Repository segments

Names that exist in one repository, such as its own types or domain abbreviations, do not belong in the built-in list.
Declare them with `sharedkernel_testing_additional_allowed_segments`, a comma-separated list read per file, so an
`.editorconfig` section can limit it to a folder. A configured entry follows the same rules as a built-in one: it is
matched exactly, forces its spelling (`bff` must be written `BFF` once `BFF` is configured) unless it is a capitalised
plain word, and never relaxes the rule for any other segment. A capitalised plain word has at least one lowercase letter:
`S3` is an acronym and forces its spelling. An invalid entry is ignored and reported once as [`SKTEST021`](#sktest021).
There is no setting to remove or respell a built-in entry.

## Package boundary

This package owns diagnostics for test code and for libraries that declare test assertions. Do not move `SKTEST*` rules
into production analyzer packages, and do not add conventions for regular production source here. Consumers that
neither build test projects nor declare test assertions should not need this package.

## See Also

- [SharedKernel.Testing.CodeFixes](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Testing.CodeFixes/README.md)
- `tests/AGENTS.md`

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Testing.Analyzers`. C# namespace: `SharedKernel.Testing.Analyzers`. Assembly/project identity: `SharedKernel.Testing.Analyzers`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## SKTEST011

This suggestion applies inside xUnit facts and theories to an adjacent, single-variable lambda
local used exactly once by `SharedKernel.Testing.Assertions.ShouldAssertionExtensions.ShouldThrow`
or `ShouldThrowAssignableTo`. The diagnostic and code fix share the same semantic checks.
The fix removes the local and calls the existing static extension method with the inline lambda.
Roslyn must bind that call to the exact same constructed overload before a suggestion is offered.

```csharp
Action action = () => service.Execute();
action.ShouldThrow<InvalidOperationException>();

// When overload binding is identical:
ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(() => service.Execute());
```

`Action`, `Func<object?>`, and `Func<Task>` keep their original synchronous, property-accessor,
and asynchronous contracts. Async assertions remain awaited. Named arguments, lambda comments,
and surrounding comments are retained. Calls must be direct statements, returns, or single-local
initializers, optionally awaited. Method groups, casts, reassigned or reused locals,
intervening statements, nested functions, switch arms, conditional calls, declaration-interior
comments, directives, and overload changes receive no suggestion. In particular, a throw-only
lambda can select a different delegate overload when inlined; keep the typed local in that case.
Unrelated assertion APIs and production methods are excluded. Fix All remains unavailable.

Use `dotnet_diagnostic.SKTEST011.severity = none` to retain named delegates throughout a project,
or a narrow suppression when a particular name explains assertion intent. The default is a
non-blocking suggestion; this rule does not require an application migration.

## SKTEST010

Test `ActivityListener.ShouldListenTo` lambdas must compare the intended `ActivitySource` instance, for example
`source => ReferenceEquals(source, expectedSource)`. The analyzer reports the first read of the lambda parameter's
`ActivitySource.Name`, including helper files, object initializers, later assignments, equality and `string.Equals`.
Generated code, method groups and stored predicates are outside this rule's direct-lambda analysis. No code fix
infers a source instance from a name. Ordinary assertions on `activity.Source.Name` remain valid.
Identity isolates distinct same-name sources; tests sharing one static source must also correlate trace/parent IDs
or retain justified serialization.

Matching a name is not reported when no accessible field or property holds the source, so the test cannot compare it by
identity: the name is compared for equality, or as a `StartsWith` prefix, with a static member of a referenced assembly
(such as a library's `SourceName` constant) or with a literal that names a referenced assembly or namespace (such as
`"Npgsql"` or `"Microsoft.AspNetCore"`), and none of those assemblies exposes an accessible `ActivitySource` field or
property in the named namespace (or anywhere in an assembly matched by a member, or by its name without such a namespace).
Only an assembly that declares a type of its own in a namespace owns it: types that a source generator or the compiler
emitted there (file-local types, `GeneratedCode` or `CompilerGenerated` types, types declared only in generated files),
such as the OpenAPI generator's `Microsoft.AspNetCore.OpenApi.Generated` types in an application assembly, do not count.
Such a subscription is process-global, so the test must still correlate trace or parent IDs. Names that belong
to the test's own assembly, and names that match no referenced assembly or namespace, are still reported.

## SKTEST016

Construct explicitly named `sut` or `systemUnderTest` variables in Arrange. This conservative rule analyzes semantic
xUnit Fact/Theory methods only when they contain exactly one ordered `// Arrange`, `// Act`, `// Assert` marker set.
It reports direct explicit or target-typed object creation assigned to these names in Act. Other variable names,
factory calls, bUnit `Render<T>()`, nested lambdas and local functions are outside this rule. Moving construction
can change evaluation order, so no code fix is registered.

## SKTEST017

Assertion libraries give every public `Should*` assertion an overload that takes `string userMessage`, the reason the
test expects the assertion to hold. The rule is disabled by default. Enable it only in projects that declare
assertions, for example in the project's `.editorconfig`:

```ini
[*.cs]
# Assertion libraries give every public Should* assertion a userMessage overload.
dotnet_diagnostic.SKTEST017.severity = warning
```

A method is an assertion when all of these hold:

- It is an ordinary static extension method with a `this` parameter. Members of C# 14 `extension` blocks are outside
  this rule.
- It and its containing type are public.
- Its name is `Should` followed by an uppercase letter.
- It returns neither `bool` nor `bool?`, which keeps predicates such as `ShouldHandleAsFailure` out.
- It has no `[Obsolete]` attribute and is not generated code.

Severity alone decides where the rule applies; there is no namespace, assembly, or test-framework heuristic.

The overload takes `string userMessage` after the other parameters and before a trailing `CancellationToken`. The
parameters before it keep their types, ref kinds, attributes, and `this`, but lose `params` and default values, so a
`params` parameter becomes a plain array. A trailing token keeps its default. The name, type parameters, constraints,
and return type stay the same. For example, these assertions take these overloads:

```csharp
public static void ShouldBeOneOf<T>(this T actual, params T[] expected)
public static void ShouldBeOneOf<T>(this T actual, T[] expected, string userMessage)

public static Task ShouldHaveStatus(this HttpResponseMessage actual, HttpStatusCode expected,
    string? reason = null, CancellationToken cancellationToken = default)
public static Task ShouldHaveStatus(this HttpResponseMessage actual, HttpStatusCode expected,
    string? reason, string userMessage, CancellationToken cancellationToken = default)
```

An assertion with an optional trailing token, as in the second example, and its overload then both have optional
parameters. PublicApiAnalyzers reports such a pair as RS0026 while either one is unshipped, and a required token would
make RS0027 report the assertion instead, so no overload shape satisfies both rules. Projects that enforce RS0026
suppress it for such pairs.

An assertion is covered, and not reported, when either of these holds:

- It has a `string` parameter named `userMessage` after its `this` parameter, optional or not, as `ShouldBeTrue` and
  `ShouldBeFalse` have.
- Its type declares a same-named public extension overload with as many type parameters, whose parameter types and ref
  kinds match the overload shape and whose parameter at the message position is named `userMessage`. Types compare as
  C# signatures do, so `dynamic` matches `object` and tuple element names do not matter. Other parameter names,
  type-parameter names, constraints, return type, `params`, and default values do not matter either.

A message after the trailing token, an overload in another type, or an overload that is not a public extension method
does not cover an assertion. A partial assertion is reported once, at its definition.

The diagnostic message names the reason when the code fix cannot add the overload:

| Condition | Reason |
| --- | --- |
| Another overload already has the overload's parameter types and is not a public extension method with `userMessage` at the message position | The overload would not compile (CS0111). |
| A partial method | The code fix does not copy partial declarations. |
| A parameter named `userMessage` that does not cover the assertion, such as the `this` parameter | The overload's message parameter would have the same name. |
| A `ref`, `in`, or `out` parameter, a ref struct, pointer, or function-pointer parameter, a parameter of a type parameter that allows ref structs, or `__arglist` | A lambda cannot capture or forward it. |
| A by-reference return, a ref struct or a type parameter that allows ref structs, an iterator, `async void`, an awaitable other than `Task` and `Task<T>`, an `IEnumerable`, `IEnumerator`, `IAsyncEnumerable<T>`, or `IAsyncEnumerator<T>` result, or a delegate result | The helper cannot forward the result. A `ValueTask` lambda would bind to `Func<T>`, so the message would be lost without an error, and a sequence or a delegate can fail after the helper has returned it. An awaitable is found through base types, interfaces, and type-parameter constraints. |
| A `[NotNull]` parameter | Its null state does not flow out of a lambda. |
| A `[DoesNotReturn]` method | The forwarder returns, which CS8763 reports. |
| An `[AllowNull]` parameter whose type is a type parameter without a `struct` constraint | A maybe-null argument makes the forwarded call infer a nullable type argument, which the compiler reports. |
| A `[SuppressMessage]` or `[UnconditionalSuppressMessage]` for a rule other than `SKTEST017` | The suppression does not cover the overload, and a rule that inspects the signature would report it. |
| An overload with the same parameters plus a trailing `StringComparison`, `IFormatProvider`, or `CultureInfo` | Forwarding to the assertion would omit the parameter that CA1307, CA1305, or CA1304 requires. |
| An optional parameter before the message, without an optional trailing `CancellationToken` | Those parameters would become required in the overload, which RS0027 reports on the assertion. |
| No optional parameter, and a public overload of any arity that has optional parameters and no more parameters than the overload | That overload would no longer have the most parameters, which RS0027 reports on it. |
| Another overload with the overload's parameter types except at the message position, where it takes a string through a type parameter or an implicit conversion, or a last `params` array whose element type both a string and the array convert to, such as `object` | Existing calls that pass a string there would bind to the overload without a diagnostic. |

Write the `[NotNull]`, CA1307, CA1305, and CA1304 overloads by hand: assign the checked value back to the `[NotNull]`
parameter, and forward to the overload with the comparison, format provider, or culture that the assertion uses. Give a
hand-written overload of a suppressed assertion its own justified suppression. Keep a same-signature assertion and
suppress its diagnostic with a justification, or rename one of the overloads in a breaking change.

The code fix adds the overload after the assertion with the expression body
`WithUserMessage(userMessage, () => actual.Name(arguments))`, and writes type arguments only where inference cannot
supply them. It copies the assertion's documentation, adds the `userMessage` condition to its `ArgumentNullException`
exception element or adds that element, and adds a `userMessage` parameter line when the assertion documents its
parameters; CS1573 reports a comment that documents only some of them. It needs an accessible static `WithUserMessage`
method with the four shapes `(string, Action)`, `(string, Func<T>)`, `(string, Func<Task>)`, and
`(string, Func<Task<T>>)`, for example through `using static`. Without one, the diagnostic is still reported but no
fix is offered. The fix is offered only when the forwarded call binds to the assertion, the `WithUserMessage` call binds
to a static method whose first parameter is a `string` and, for a `Task` or `Task<T>` result, whose delegate returns a
task, no extension `GetAwaiter` makes another result awaitable, the project gains no compiler warning or error, and the
assertion is covered afterwards. The fix assumes that the assertion completes its checks before it returns; write the
overload by hand for any other lazily evaluated result.

Fix All is unavailable. Apply the fix to a whole project with the code-fix runner, then add the public API lines that
RS0016 reports:

```bash
dotnet run --project tools/SharedKernel.Testing.CodeFixRunner -c Release -- <project> --diagnostic SKTEST017
dotnet format analyzers <project> --diagnostics RS0016 --severity warn
```

## SKTEST018

Every xUnit test declares the seam it exercises. A test satisfies the rule when its method, its class or an enclosing
or base class, or its assembly carries `[TestScope(TestScope.X)]` (`SharedKernel.Testing.Xunit`) or
`[Trait("Scope", "<value>")]`. The nearest level that declares a scope wins, so a method scope overrides a class scope.

The rule reports three cases at the test method:

- `missing`: no scope at any level.
- `unknown`: the winning scope is outside the allowed set, including an undefined `TestScope` value.
- `conflicting`: two different scopes at the winning level. The same scope declared twice is not a conflict.

The allowed set is the `TestScope` values (`unit`, `behavior`, `component`, `contract`, `ui-integration`,
`integration`, `system`, `architecture`). Narrow it per repository:

```ini
[*.cs]
sharedkernel_testing_allowed_scopes = unit, integration
```

The rule reports at suggestion severity so adoption can be staged. Promote it once the repository is fully tagged:

```ini
[*.cs]
dotnet_diagnostic.SKTEST018.severity = warning
```

The code fix, offered only for a missing scope, adds one action per allowed scope to the test class. It writes the typed
attribute when `SharedKernel.Testing.TestScopeAttribute` is referenced and `[Trait("Scope", ...)]` otherwise.

## SKTEST019 (retired)

`SKTEST019` checked that `CallProxy.Create<TService>` wrapped a public interface, which the runtime-generated proxy needed.
`CallProxy` is now source-generated: the CallProxy generator in `PandaBear.SharedKernel.Testing` reports a type that is not
an interface as `SKPRX001` and an interface the test assembly cannot implement as `SKPRX002`, both as errors (see
[the generator README](../SharedKernel.Testing.SourceGenerator/README.md)). Internal interfaces are supported now. Remove any
`dotnet_diagnostic.SKTEST019.severity` setting.

## SKTEST020

Playwright .NET's `IPage.WaitForURLAsync` and `IFrame.WaitForURLAsync` read the current address and only then subscribe to
navigation events, which arrive on another thread; a navigation that lands in between is lost and the wait times out
(a known Playwright .NET race). The rule reports `IPage.WaitForURLAsync` calls with a string argument, the waits that
`ExpectPath` can replace; regular expression, predicate and frame waits are not reported. `page.ExpectPath(uri)` and `page.ExpectPath(baseUri, "path")`
from `SharedKernel.Testing.Playwright` poll the address in the driver instead. The code fix rewrites a page wait for one exact
absolute `http` or `https` address (a constant, an interpolated string that starts with a literal `http://` or `https://`
and has no glob characters, or `uri.ToString()`) when `ExpectPath` is referenced; relative addresses, globs and options are left
for a person.

## SKTEST021

`sharedkernel_testing_additional_allowed_segments` takes a comma-separated list of whole test method name segments. The
rule reports each entry the analyzer ignores, once per compilation:

- an empty entry, for example from `BFF,,Errors` or a trailing comma;
- an entry that starts with a digit (`2FA`) or contains an underscore, hyphen or other character that is not a letter or
  digit (`Integration_Event`, `Foo-Bar`);
- an entry that equals a built-in segment ignoring case (`Json`), because it would override the built-in spelling.

```ini
[tests/**.cs]
sharedkernel_testing_additional_allowed_segments = BFF, IntegrationEvent, Errors
```

## SKTEST022

A `StringWriter` ends each line with `Environment.NewLine`: `"\r\n"` on Windows and `"\n"` elsewhere. A test that hands one
to a command-line tool or a console and compares the captured text with a `"\n"` expectation therefore passes on Linux and
fails only on Windows. The rule reports each creation of `System.IO.StringWriter` itself, including a target-typed `new()`,
whose object initializer does not set `NewLine`, in a compilation that references xUnit. Derived writers and
`InvariantStringWriter` are not reported.

Use `SharedKernel.Testing.InvariantStringWriter` from `PandaBear.SharedKernel.Testing`, which ends lines with `"\n"` and formats
with the invariant culture on every operating system. When a test needs a specific line ending, set it explicitly:
`new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\r\n" }`. The code fix replaces `new StringWriter()` and
`new StringWriter(CultureInfo.InvariantCulture)` with `new InvariantStringWriter()` when the compilation references
`PandaBear.SharedKernel.Testing`; a writer over a caller's `StringBuilder` or with another format provider is left for a
person, because the replacement would drop the builder or change how values are formatted.

## SKTEST023

Enable this rule in suites that obtain their dependencies through typed fixtures. It checks explicitly written operations
inside xUnit facts and theories, including expression bodies, assertion delegates, and local functions. It recognizes
Microsoft dependency injection symbols for `ServiceCollection` construction, provider builds, synchronous and asynchronous
scope creation, and single, multiple, and keyed service resolution. It also recognizes direct calls to dependency
injection interface implementations, including `IServiceProvider.GetService` on a concrete provider. Aliases and
target-typed construction resolve to the same symbols. Unrelated operations with the same names and fixture setup outside
test bodies remain available.

Enable the warning for the participating paths in the repository’s `.editorconfig`. Use a separate path entry for an
approved suite that exercises the container itself, with a comment recording why the exception applies.

```ini
[tests/**/*.cs]
dotnet_diagnostic.SKTEST023.severity = warning

# These tests verify container behavior against the real service provider.
[tests/ContainerContractTests/**/*.cs]
dotnet_diagnostic.SKTEST023.severity = none
```

## SKTEST024

Calls to Playwright’s `IPage.WaitForTimeoutAsync` and `IFrame.WaitForTimeoutAsync` sleep for a fixed duration. A test can
still observe an incomplete transition after that duration. Wait for the readiness signal the test actually needs, such as
a locator assertion, a condition, or an event. See the [Playwright page API] and the [Playwright frame API].

Condition waits, their timeout settings, `Task.Delay` used for other test behavior, and unrelated methods with the same
name are allowed. Choose the readiness signal for the scenario when replacing a fixed delay.

Enable the warning for the participating browser test paths in the repository’s `.editorconfig`. Use an exact path and
a reason for a reviewed exception.

```ini
[tests/BrowserTests/**/*.cs]
dotnet_diagnostic.SKTEST024.severity = warning

# This manually run reproduction observes browser behavior during a fixed interval.
[tests/BrowserTests/Diagnostics/FixedIntervalReproduction.cs]
dotnet_diagnostic.SKTEST024.severity = none
```

[Playwright page API]: https://playwright.dev/dotnet/docs/api/class-page#page-wait-for-timeout
[Playwright frame API]: https://playwright.dev/dotnet/docs/api/class-frame#frame-wait-for-timeout

## SKTEST025

A test that is always skipped never runs, so the behavior it describes is no longer checked. xUnit v3 models a conditional
skip on the attribute: `Skip` holds the reason, and `SkipUnless` or `SkipWhen` names a public static `bool` property
(on the test class, or on `SkipType`) that decides at run time. Without either, `Skip` skips every run. The rule reports:

- `Skip` set to a non-null value without `SkipUnless` or `SkipWhen` on `[Fact]`, `[Theory]`, and any attribute that derives
  from them;
- the same on a data attribute that implements `Xunit.v3.IDataAttribute`, such as `[InlineData]` and `[MemberData]`, which
  skips one data row; and xUnit v2's `Xunit.Sdk.DataAttribute`, which has no condition at all;
- `Assert.Skip(...)` written as a statement of the test method body itself, when no earlier statement of that body can
  return first; inside an `if`, a loop, a `switch`, a `try`, a `catch`, a lambda, a local function, or a helper method, a
  condition decides whether it runs;
- a `TheoryDataRow` created with a constant `Skip` and without `SkipUnless` or `SkipWhen` in its object initializer, and
  `WithSkip("...")` called on such a row, directly or after other `With*` calls; a row read from a variable or returned by
  a method can carry a condition and is not followed, and `WithSkip(null)` turns the skip off;
- `Assert.SkipWhen(true, ...)` and `Assert.SkipUnless(false, ...)` with a constant condition.

```csharp
[Fact(Skip = "Flaky on CI")]                                                        // reported
[Fact(Skip = "Needs Docker", SkipUnless = nameof(Docker.IsAvailable), SkipType = typeof(Docker))]  // compliant
public void Starts_the_container() => Assert.SkipUnless(Docker.IsAvailable, "Needs Docker");      // compliant
```

Only `Skip`, `SkipUnless`, and `SkipWhen` written at the usage site are read, so a bare derived attribute such as
`[LinuxFact]`, whose constructor sets the skip and its condition, is never reported. A derived attribute can also make a
usage-site `Skip` conditional, because its constructor may set `SkipUnless` or `SkipWhen` and the usage only replaces the
message: the rule reads the constructors of a derived attribute declared in the same compilation and does not report it
when one assigns `SkipUnless` or `SkipWhen`. A derived attribute from a referenced assembly hides its constructor body, so
a `Skip` on it is trusted and not reported. There is no code fix:
only a person can name the condition. Fix or delete the test, or name the condition. When a test must stay unconditionally
skipped, justify it with `[SuppressMessage(RuleCategories.Testing, RuleIds.SKTEST025, Justification = "...")]` on the method, which `SKSTYLE024`
checks.

## SKTEST026

A fixed `Thread.Sleep` or `Task.Delay` in test code is either too short on a slow machine, which makes the test flaky, or
longer than needed, which slows the suite. The rule reports both, with an `int` or `TimeSpan` duration and with or without a
cancellation token, in a test class of a compilation that references xUnit. A test class is a type that declares an xUnit
test method (`[Fact]`, `[Theory]`, or an attribute derived from them) or inherits one from a base class; the types nested in
it belong to it. A test double outside a test class, such as a fake server that simulates a slow reply, is not checked. Wait for the event, task, or state the test
depends on, or advance a controlled `TimeProvider`.

Not reported:

- an infinite wait that ends through cancellation: `Timeout.Infinite`, the constant `-1`, or `Timeout.InfiniteTimeSpan`,
  as in `await Task.Delay(Timeout.InfiniteTimeSpan, ct)`;
- the `Task.Delay` overloads that take a `TimeProvider`, whose delay a fake provider controls;
- the interval of a poll: a delay in the body of a `while` or `do` loop, of a `for` loop whose condition reads more than its
  own counters, or of a counted `for` or `foreach` loop whose body can leave early with `return`, `throw`, or `break`, such
  as `while (!File.Exists(marker)) { await Task.Delay(20, ct); }`; a counted loop without an exit repeats a fixed wait and
  is reported, and a lambda or local function inside the loop is not a poll;
- a timeout: a `Task.Delay` passed to `Task.WhenAny`, as in `await Task.WhenAny(work, Task.Delay(budget, ct))`, which
  waits for the work and gives up after the budget;
- Playwright's `WaitForTimeoutAsync`, which `SKTEST024` covers, and unrelated methods named `Delay` or `Sleep`.

There is no code fix: the replacement depends on what the test waits for.

Production code, in a compilation without a test framework, is covered by
[`SKSTYLE028`](../SharedKernel.Style.Analyzers/README.md#skstyle028), which requires a `TimeProvider` for every finite
delay, poll intervals and timeouts included.

## SKTEST027

Each xUnit test method with a body marks what it exercises with a `// Act` line (a reason may follow as `// Act: …`), or `// Act, Assert` where one call does
both. `// Arrange` stays optional. `SKTEST007` still checks the order of a complete marker set.

The code fix is offered only where the phases cannot be read two ways: a body of one statement, or one declared result
followed only by `Should*` assertions on it, in a body without other line comments.

```ini
[tests/**.cs]
dotnet_diagnostic.SKTEST027.severity = warning
```

## SKTEST028

`Environment.SetEnvironmentVariable` changes the whole test process. A variable that a test, a helper or a fixture sets and
never restores changes every later test of the module, and a failure then depends on the order in which the tests ran.
The rule reports the call in a compilation that references xUnit.

```csharp
Environment.SetEnvironmentVariable("FORGE_TOKEN", token);            // SKTEST028

using var scope = new EnvironmentVariableScope("FORGE_TOKEN", token); // compliant
```

Not reported:

- a call in a type that implements `IDisposable` or `IAsyncDisposable`, also through a base type. That is the shape of a
  scope that restores the variable when it is disposed, such as `EnvironmentVariableScope` in `SharedKernel.Testing` or
  a fixture. The rule does not check that the type restores the value;
- a call in a member that sets the same variable again in a `finally` block, and the call in that block: the member
  restores the variable also when the code between them throws. A restore after the code, without `finally`, is reported
  with its set;
- a call in a method with `[ModuleInitializer]`: it runs once before the first test, so every test of the module sees the
  same value;
- production code and same-named methods of other types.

There is no code fix: the scope has to live as long as the code that reads the variable. Tests that change the same
variable also have to run in one serial collection.

## SKTEST029

The instance members of the key and hash types in `System.Security.Cryptography` are not thread-safe. On Windows,
`RSA.Create(2048)` generates its key at the first use, so two threads that reach a shared instance at that moment can each see
another key. Tests run in parallel, so such a test fails now and then. The rule reports a static field or automatic property
whose type is an asymmetric algorithm, a symmetric algorithm, a hash algorithm or `IncrementalHash`, also inside a `Lazy<T>`,
which makes only the creation safe.

```csharp
private static readonly Lazy<RSA> Key = new(() => RSA.Create(2048)); // SKTEST029

private static readonly Lazy<string> Pem = new(() =>                 // compliant
{
    using var key = RSA.Create(2048);
    return key.ExportPkcs8PrivateKeyPem();
});
```

Import the text into a new object where it is used. For a hash, call a static method such as `SHA256.HashData`. A
`[ThreadStatic]` field, an instance field and a property that creates an object for each call are not reported. There is no code
fix, because the callers decide who disposes the object.
