# Test assertion conventions

Mark the phases of every test with `// Arrange`, `// Act`, and `// Assert` comment lines, each once and in that order,
with a blank line before `// Act` and `// Assert`. Omit `// Arrange` when a test needs no setup. Keep the result of the
act in a named local and check it under `// Assert`; an exception assertion that returns the exception belongs under
`// Act`. Use a single `// Act, Assert` line only when one call both acts and asserts and nothing else is checked.
`SKTEST007` reports a complete marker set out of order. `SKTEST027` reports a test without
an `// Act` marker.

State why an assertion holds in its message instead of a comment. Every `Should*` assertion in
`SharedKernel.Testing.Assertions`, `SharedKernel.Testing.Http`, and `SharedKernel.Testing.Playwright` takes the reason as
`userMessage` after its other arguments and before a trailing `CancellationToken`, and the failure message starts with
it. Pass the values of a `params` assertion as an array to add a message. Name the argument (`userMessage: "..."`) when
the argument before it is also a string. `ShouldBeTrue` and `ShouldBeFalse` take it as an optional argument.
Check an argument exception's parameter name on the exception that `ShouldThrow<T>` returns. Keep
comments for setup and for how an act works.

Use the capability-specific `Should*` APIs so failures describe the assertion that failed.
Keep domain setup local and preserve cancellation, isolation, and cleanup assertions when replacing an assertion.

- Use `items.ShouldHaveSingleItem()` or `items.ShouldHaveSingleItem(item => ...)` for uniqueness,
  including retrieval during Arrange or Act. `SKTEST012` reports semantic Enumerable/Queryable
  `Single` calls inside xUnit tests. Deliberately exercising `Single` inside a `ShouldThrow*` or
  xUnit exception assertion is allowed. Async provider methods are outside this rule.
- Use a semantic assertion when available, or name an expression before asserting it. For example,
  retain an equality-operator test as `var areEqual = left == right; areEqual.ShouldBeTrue();`.
  Do not replace operator tests with an assertion that uses different equality semantics.
  `SKTEST013` reports parenthesized `Should*` receivers, including redundant parentheses and awaited
  results. Await the result into a named local first. No automatic semantic assertion is guessed.
  Explicitly typed exception delegates can remain typed arguments to static
  `ShouldAssertionExtensions.ShouldThrow<TException>(...)`, preserving overload selection.
- Never let conditional access skip an assertion. Replace `value?.Title.ShouldBe(expected)` with
  `var actualTitle = value?.Title; actualTitle.ShouldNotBeNull().ShouldBe(expected);`.
  `SKTEST014` reports conditional `ShouldBe*` execution. The code fix supports standalone block
  statements, evaluates the projected receiver once, and fails explicitly when it is null.
  Intentional null expectations require guarding the parent explicitly instead, for example
  `value.ShouldNotBeNull().Title.ShouldBeNull()`; no projected-value fix is offered for those cases.
- Use `await page.ShouldHaveTitle(expectedTitle)` from `SharedKernel.Testing.Playwright` for default
  string title assertions. `SKTEST015` reports the equivalent direct Playwright call; a message given to
  `Expect(page, message)` moves to `ShouldHaveTitle(expectedTitle, userMessage)`. Regex titles,
  explicit options, and assertions without a matching repository wrapper remain outside this rule.
  The specialized Playwright implementation may call the native assertion API directly.
- Check paths with `ShouldExistAsFile`, `ShouldNotExistAsFile`, `ShouldExistAsDirectory`, and
  `ShouldNotExistAsDirectory` from `SharedKernel.Testing.Assertions` instead of a Boolean assertion on
  `File.Exists` or `Directory.Exists`: a failure names the path and the expected entry type, with the
  caller's reason first. An absence assertion passes for a missing path and for an entry of the other
  type. Well-formed paths use the platform predicate, including its treatment of inaccessible paths and
  symbolic links; an empty or whitespace path is a parameter error.
- Use `ShouldBeSuccess` and `ShouldBeFailure` on results; tests of the result type itself may assert on
  `IsSuccess` and `IsFailure` as part of its contract. Use `ShouldBeProblem` for problem responses and a
  plain status-code comparison otherwise. Use `ShouldAllSatisfy` for a loop that only asserts.
- Keep the exception that `ShouldThrow` returns and assert its message, parameter name, or inner
  exception on it. Assert recorded logs on the rendered message, the captured state, and the exception
  separately, as the log recorders expose them.

The Single fix is offered only when the resulting invocation binds to the repository assertion API
and compiles. Unsupported predicate expression trees, named argument forms, conditional shapes,
and incompatible overloads need a manual rewrite. Fix All is not available for these fixes.

Strict test names write listed terms in their listed spelling, such as `API`, `AsyncAPI`, `HTTP2`, `JSON`, `GUID`,
`ID`, `UI`, `ValueTask`, `HttpClient`, `DbContext`, `xUnit`, and diagnostic IDs such as `SKTEST004`: `json` or `Json`
as a whole segment is reported, while words that merely contain a term, such as `main`, are not. A repository adds its
own terms with `sharedkernel_testing_additional_allowed_segments`. The underscore-name code fix applies the listed
spelling. See the [testing analyzer README](../src/SharedKernel/SharedKernel.Testing.Analyzers/README.md#listed-segments)
for the full list and rules.

These diagnostics live in the testing analyzer package, so neutral metadata and generic assertions
take no Playwright dependency. The invocation rules do not apply to production methods or to
unrelated APIs of the same name.

Initialize and capture the expected source before registering a test ActivityListener: source construction invokes
existing global listeners, so resolving an uninitialized static source inside the predicate can miss its first activity.
Use exact source identity in predicates, including helper files. Preserve trace or parent
correlation when tests intentionally share a static source. SKTEST010 enforces direct name-based predicates;
SKTEST016 keeps explicitly named SUT construction out of a complete explicit AAA Act block. Neither has an
automatic move/inference fix. SKSTYLE014 requires TimeProvider for wall-clock reads and SKSTYLE028 for production
delays; pass controlled providers for time-dependent assertions rather than depending on elapsed real time. SKTEST028
requires an environment variable that a test sets to be restored: set it with `EnvironmentVariableScope`, in another
disposable type, or before a `finally` block that sets it again. SKTEST029 reports a static key or hash object: tests run in
parallel, so share the exported key and create the object in each test.

## Scenario objects

A test reads as one sentence when each phase says what it does and none says how. Move the mechanics out of the test
body into a scenario object that sits beside the tests of one area, and keep the three phases visible:

```csharp
// Arrange
using var repository = RepoConfigScenario.Initialized();
repository.Config.Replace("\"sourceOfTruth\": \"projection\"", "\"sourceOfTruth\": \"manual\"");

// Act
var run = await repository.Run("verify");

// Assert
run.ShouldFail(1, "integrations.github.sourceOfTruth must be projection.");
```

- **Arrange** is a scenario object with named starting states (`Initialized()`, `WithRoadmap()`) and small, named
  mutations. It owns the temporary workspace, the writers, the fakes and their cleanup. A test states only what makes
  its case differ from the starting state. Do not hide the difference in the scenario: if the test is about a manual
  source of truth, the test says `manual`.
- **Act** stays in the test and names the operation under test (`repository.Run("verify")`), never an object that
  performs the act and the assertions together. One act, one named result.
- **Assert** is a `Should*` method on that result type or on the domain type, such as `ShouldFail(exitCode, message)`.
  A custom assertion states the expectation in the caller's words and puts the state that explains a failure into its
  message. Write one when the same three-line check appears in a second test; do not write one for a single use.

Where each part lives:

| Part | Lives in | Examples |
| --- | --- | --- |
| Generic result and assertions for command-line tools | `SharedKernel.Testing.Assertions` | `CommandRun`, `ShouldSucceed`, `ShouldFail` |
| Generic lifetimes and fakes | `SharedKernel.Testing` | `TemporaryDirectory`, `InvariantStringWriter` |
| Scenario object for one component | The test project that uses it, next to its tests | `RepoConfigScenario` |
| Domain `Should*` for one component | The same test project, in a `*ShouldExtensions` file | `ShouldHaveInitializedRoadmap` |

Promote a helper to a shared package only when a second, unrelated test project needs it unchanged.

A scenario object is not a `*.Tests.Scenarios` project: that name marks a test type that exercises several components end
to end (see [Test types and project names](#test-types-and-project-names)). A scenario object is a class, not a test
type, and belongs to any test project.

Do not make a scenario object configurable through flags that the tests set and the scenario interprets; a record such as
a `LicenseScenario` that describes a repository's state is a description, not a scenario object, and is fine as an
argument to one. Do not let a scenario object assert, and do not let a `Should*` method perform the act.

## Conditional tests

A test that needs something the host may lack, such as Linux, a browser, symbolic links or an installed program, skips
through a named attribute instead of an inline `Skip`. Each attribute sets xUnit's `SkipType`, `SkipUnless` and `Skip` in its
constructor from one probe, so the condition and its reason are written once and the test reads as its requirement:

```csharp
[LinuxFact]
public async Task The_procfs_reader_reports_the_process_tree() { }

[ChromiumTheory]
[InlineData("phone")]
public async Task The_card_is_one_column(string viewport) { }
```

| Attribute | Runs when | Probe |
| --- | --- | --- |
| `LinuxFact`, `LinuxTheory` | The host is Linux | `PlatformProbes.IsLinux` |
| `UnixFact`, `UnixTheory` | The host is not Windows | `PlatformProbes.IsUnix` |
| `UnprivilegedUnixFact` | The host is not Windows and the process is not privileged | `PlatformProbes.IsUnprivilegedUnix` |
| `SymbolicLinkFact`, `SymbolicLinkTheory` | The process can create a symbolic link | `FileSystemProbes.CanCreateSymbolicLinks` |
| `AccessDenialFact` | Removing a file's permissions makes it unreadable | `FileSystemProbes.CanDenyAccess` |
| `SharedMemoryFact`, `SharedMemoryTheory` | `/dev/shm` is a tmpfs | `FileSystemProbes.IsSharedMemoryTmpfs` |
| `UnixToolsFact`, `UnixToolsTheory` | `/bin/sh`, `cat`, `env`, `head` and `yes` exist | `UnixTools.IsAvailable` |
| `ChromiumFact`, `ChromiumTheory` | Playwright can launch Chromium | `Chromium.IsInstalled` |

The probes live in `SharedKernel.Testing` (and `Chromium` in `SharedKernel.Testing.Playwright`), each beside its reason
constant; the attributes live in `SharedKernel.Testing.Xunit` and `SharedKernel.Testing.Playwright`. A condition that only
one test project uses three times or more gets a project-local attribute of the same shape beside its probe, such as
`RealProgramsFact`. A one-off condition stays inline but takes its reason from a constant on its probe:
`[Fact(SkipType = typeof(DpkgProbe), SkipUnless = nameof(DpkgProbe.IsInstalled), Skip = DpkgProbe.NotInstalledReason)]`.
Do not override `Skip` on a named attribute, and never skip a test unconditionally. The testing analyzers treat a method
marked with an attribute derived from `FactAttribute` as a test, so the conventions above still apply to it.

A skip is silent, so a CI job that is meant to provide a capability must not skip for want of it. Such a job lists the host
capabilities it provides in `REQUIRE_HOST_CAPABILITIES` (`HostCapabilities.RequiredVariable`), separated by commas, and a
probe of a listed capability that does not hold throws with its skip reason instead of returning `false`, so the test fails:

| Name | Probes |
| --- | --- |
| `unix-tools` | `UnixTools.IsAvailable` |
| `symbolic-links` | `FileSystemProbes.CanCreateSymbolicLinks` |
| `access-denial` | `FileSystemProbes.CanDenyAccess`, `PlatformProbes.IsUnprivilegedUnix` and project probes that need file permissions to bind the process |
| `shared-memory` | `FileSystemProbes.IsSharedMemoryTmpfs` |
| `powershell` | `PowerShell.IsAvailable` (PowerShell 7.4 or later, `pwsh`) |
| a program's name, such as `age`, `age-keygen`, `sops`, `git` or `podman` | project probes that find the program on `PATH` |

A capability probe passes its answer through `HostCapabilities.Require(capability, available, reason)`; a new probe of a
capability does the same, and a probe of a program uses the program's name. The operating system is not a capability:
`IsLinux`, `IsUnix` and `IsWindows` keep skipping, because CI runs some projects on Windows on purpose. Browser tests have their
own switch, `REQUIRE_BROWSER_TESTS=true` (`Chromium.RequiredVariable`). Each CI job lists only what holds on its runner; see
`.github/workflows/ci.yml`. A name that no probe uses requires nothing, so check a new name against the table.

A test must not return early when its condition fails: that reports a pass for a test that did not run. Move the condition
into a static probe property instead, even one that has to try something, such as a Git feature found by running Git once
and caching the answer (`TemporaryGitRepository.SupportsSha256` in `SharedKernel.RepoConfig.Tool.Tests.Component`). xUnit checks the
property before the test runs. Where a removed guard also told the platform analyzer (CA1416) that the host is not
Windows, mark the test `[UnsupportedOSPlatform("windows")]` or `[SupportedOSPlatform("linux")]` beside its attribute.

## Testing Windows behavior from Linux

A Linux CI host cannot run Windows. Test Windows behavior in layers and say honestly which layer a test covers:

1. Keep the operating-system dependent logic small, behind one platform decision (a runtime identifier, an archive suffix, a
   path or program name), and test everything around that decision on any host.
2. Emulate the decision itself, so the Windows branch runs on Linux.
3. Run what is native to Windows on a Windows runner, and make a test that needs it say so.

| The behavior | Do this | Skip reason or probe |
| --- | --- | --- |
| A script or tool picks a branch from the platform: runtime identifier, archive suffix, zip or tar handling, download URL | Emulate the platform decision and assert on the chosen branch. For a PowerShell script, run it with `PowerShell.CreateScriptArguments(PowerShellPlatform.Windows, ...)`; for .NET code, take the platform as a parameter or a small injected value instead of calling `OperatingSystem` inside the logic. | `[PowerShellFact]`, `PowerShell.UnavailableReason`, capability `powershell` |
| Path separators and `Path.*` results, file locking and sharing, case insensitivity, file attributes, the registry, Win32 or COM, Windows PowerShell 5.1, console control, Windows-only cmdlets and programs | Run it on a real Windows runner. Do not fake it: `Path.DirectorySeparatorChar` and the other runtime facts follow the real host, and Wine only moves the gap. | `PlatformProbes.IsWindows` with `PlatformProbes.NotWindowsReason`, as a named attribute or an inline `SkipUnless` |
| Behavior of a Unix feature a Windows host lacks | Skip on Windows with the reason. | `PlatformProbes.IsUnix`, `PlatformProbes.NotUnixReason` |

Emulate the decision, never the platform. The emulation proves that the Windows branch is selected and its logic is correct
given the facts it reads. It does not prove that the branch works on Windows: that needs the real runner. A test of the second row skips on Linux, so a CI job on Windows must run its project.
`IsWindows` is an operating-system probe and keeps skipping where the host is another system (see above), so no capability name makes a Windows-only test fail on
Linux; the Windows job is what runs it, and a test that skips there is a defect to fix, not a pass.

Emulating the platform of a PowerShell script:

```csharp
[PowerShellFact]
public static async Task Windows_branch_downloads_the_zip_archive()
{
    // Arrange
    var ct = TestContext.Current.CancellationToken;
    var script = Path.Combine(RepositoryRoot.Locate("MyRepository.slnx"), "scripts", "install.ps1");

    // Act
    var result = await TestProcess.Run(
        PowerShell.Executable,
        Environment.CurrentDirectory,
        PowerShell.CreateScriptArguments(PowerShellPlatform.Windows, script, ["-Version", "1.2.3"]),
        ct);

    // Assert
    result.ExitCode.ShouldBe(0, result.StandardError);
    result.StandardOutput.ShouldContain("tool-1.2.3-win-x64.zip");
}
```

`PowerShell.CreatePrelude` and `PowerShell.CreateScriptArguments` set `$IsWindows`, `$IsLinux` and `$IsMacOS` so exactly one is
true. The script path and every argument travel as separate process arguments (`-CommandWithArgs`, PowerShell 7.4 or later),
so no quoting is needed and untrusted text is never part of the command string. The script path must be fully qualified, and
arguments bind as on a command line: a value that starts with `-` and a letter can bind as a parameter name, so pass such a
value after its parameter name. A CI job that has `pwsh` lists `powershell` in `REQUIRE_HOST_CAPABILITIES`, so a missing `pwsh`
fails instead of skipping. The GitHub-hosted Ubuntu and Windows images list PowerShell 7.6 in their installed software
([Ubuntu 24.04 image](https://github.com/actions/runner-images/blob/main/images/ubuntu/Ubuntu2404-Readme.md)), above the 7.4 floor;
the failure message names the missing version, so an image that drops below it is found at once, not silently skipped.

What the emulation does not change: `$PSVersionTable.Platform` and `.OS`, `$env:OS`, path separators and the results of
`Join-Path` and `[System.IO.Path]`, file locking, permissions and case sensitivity, the registry, Win32, Windows PowerShell 5.1,
console control, and the presence of Windows-only cmdlets and programs. A script that reads any of them in its Windows branch needs a Windows runner. The helper does not define fake cmdlets: a test
that must fake a cmdlet such as `Invoke-WebRequest` writes its own wrapper script, which defines the fake and then runs the
script under test.

Facts behind the helper, verified with PowerShell 7.6 on Linux:

- `$IsWindows`, `$IsLinux` and `$IsMacOS` are read-only and all-scope automatic variables
  ([about_Automatic_Variables](https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/about_automatic_variables)).
- `$global:IsWindows = $true` fails with a read-only error; `Set-Variable -Name IsWindows -Value $true -Force -Scope Global`
  overwrites the value and keeps both options, so a script run from the same session sees it
  ([Set-Variable](https://learn.microsoft.com/powershell/module/microsoft.powershell.utility/set-variable)).
- Setting only one variable leaves two true or none, so the helper sets all three.
- `pwsh -CommandWithArgs` runs a command with the remaining arguments in `$args`, without joining them into the command text
  ([about_Pwsh](https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/about_pwsh)); `-Command` does not
  populate `$args`.

## File modes

A test that creates files for code that checks who may write to them must not depend on the file mode mask (`umask`) of the
shell that starts it: a build agent has 022, and a workstation often has 002, which lets the group write to every new
directory. Name the mode where one directory matters, as `Directory.CreateDirectory(path, mode)` or `File.SetUnixFileMode`
do. A test project whose tests create many such directories sets the mask of its own process once, before the first test:
`TestFileModeMask` in `tests/SharedKernel.Workstation.Tests.Unit` does that with a module initializer, and the test projects
of the Workstation tool and the Packages tool link the same file.

## Captured output

Capture the text a command-line tool, a console or any other `TextWriter` consumer writes with
`SharedKernel.Testing.InvariantStringWriter`. It ends each line with `"\n"` and formats with the invariant culture, so the
captured text is the same on Linux, macOS and Windows and an expectation is written once with `"\n"`. A plain
`StringWriter` ends lines with `Environment.NewLine`, so a `"\n"` expectation passes on Linux and fails only on Windows.
Write expectations for captured lines with `"\n"`, not `Environment.NewLine`; keep `Environment.NewLine` only where the
code under test writes it explicitly, or for the output of a real child process. A test that needs another line ending,
such as one that checks a writer passes on its target's line ending, sets it in the initializer:
`new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\r\n" }`. `SKTEST022` reports every other
`new StringWriter(...)` in a test project, and its code fix replaces `new StringWriter()` and
`new StringWriter(CultureInfo.InvariantCulture)` with `new InvariantStringWriter()`.

## Log output

Code under test logs to the output of the test it runs for, never to the process console. `dotnet test` (.NET 11 SDK)
streams what a test process writes to its console for every test, passing or not, while the runner shows a test's own
output only when the test fails. `SharedKernel.Testing.TestOutputLoggerProvider` writes each entry to the test it belongs to
(the test running where it is logged, else the test that created the provider); `WebApplicationTestHost`,
`KestrelTestHost` and `AspireTestApplication` use it in place of the console logger. Add it to a service collection a test
builds itself: `services.AddLogging(logging => logging.AddProvider(new TestOutputLoggerProvider()))`.

## Testing package boundaries

Each testing package owns one kind of helper and takes only the dependencies that kind needs. Add a helper to the package that
already owns its kind; add a package only when a new kind needs a dependency that no existing package may take.

| Package | Owns | May depend on |
| --- | --- | --- |
| `SharedKernel.Testing` | Traits, environment scopes, temporary directories, stream and executable doubles, file-system and platform probes | `SharedKernel.CodeAnalysis`, `SharedKernel.Processes`, its call proxy source generator; no test framework |
| `SharedKernel.Testing.Assertions` | `Should*` assertions for xUnit, `Result` and entity identity | `SharedKernel.Results` |
| `SharedKernel.Testing.Xunit` | Typed trait attributes (`TestScope`, `TestHost`, `TestFocus`, `TestPriority`, `TestArea`, `TestSurface`), named conditional test attributes (`LinuxFact`, `UnixFact`, ...), `TestOutputLoggerProvider` | `SharedKernel.Testing`, xUnit |
| `SharedKernel.Testing.Http` | Assertions on HTTP responses and problem details, delegate handler, tracking content | `SharedKernel.Testing.Assertions` |
| `SharedKernel.Testing.EntityFrameworkCore` | Minimal `TestDbContext` and `TestEntity` | `Microsoft.EntityFrameworkCore.Relational` |
| `SharedKernel.Testing.Sqlite` | Private in-memory SQLite database per test | `Microsoft.Data.Sqlite.Core` |
| `SharedKernel.Testing.Logging` | Recording and throwing `ILogger` fakes | `Microsoft.Extensions.Logging.Abstractions` |
| `SharedKernel.Testing.AI` | Fixed-result and failing `IImageTextGenerator` with request capture | `SharedKernel.AI` |
| `SharedKernel.Testing.MalwareScanning` | Clean, infected, throwing, blocking, and recording `IMalwareScanner` fakes | `SharedKernel.MalwareScanning` |
| `SharedKernel.Testing.AspNetCore` | Web application factory helpers, the endpoint permission check, form-file, browser-file and throwing-cache fakes | ASP.NET Core testing, `SharedKernel.Testing.Xunit` |
| `SharedKernel.Testing.Web` | bUnit element assertions | bUnit |
| `SharedKernel.Testing.Playwright` | Playwright assertions, `ChromiumFact` and `ChromiumTheory` | Playwright, `SharedKernel.Testing.AspNetCore` |
| `SharedKernel.Testing.Domain` | Domain event dispatcher and dispatch handler fakes | `SharedKernel.Domain` |
| `SharedKernel.Testing.Mediator` | Reference mediator test dispatcher | `SharedKernel.Mediator.Abstractions` |
| `SharedKernel.Testing.Messaging` | Event envelope publisher and integration event handler fakes | `SharedKernel.Messaging`, `SharedKernel.Messaging.IntegrationEvents` |
| `SharedKernel.Testing.EventSourcing` | In-memory event store with call recording and failure, cancellation and conflict injection | `SharedKernel.EventSourcing` |
| `SharedKernel.Testing.Idempotency` | In-memory idempotency store with call recording and failure, cancellation and conflict injection | `SharedKernel.Idempotency.Abstractions` |
| `SharedKernel.Testing.ObjectStorage` | In-memory object store with call recording and failure injection | `SharedKernel.ObjectStorage` |
| `SharedKernel.Testing.Data` | Deterministic data helpers | No SharedKernel package |
| `SharedKernel.Testing.Snapshots` | Snapshot text helpers | `SharedKernel.IO` |
| `SharedKernel.Testing.Roslyn` | Compilation, analyzer, generator, and code fix test harnesses | Roslyn, Roslyn Workspaces, `SharedKernel.GovernedLiterals.Build` |
| `SharedKernel.GovernedLiterals.Build` | Build-only target that records compiler inputs for the governed-constant check | No package |
| `SharedKernel.Testing.Analyzers` and `SharedKernel.Testing.CodeFixes` | Analyzers and code fixes for test conventions | Roslyn; code fixes depend on the analyzers |
| `SharedKernel.IntegrationTesting` | Aspire and PostgreSQL integration-test helpers | Aspire testing, `SharedKernel.Testing.Xunit` |
| `SharedKernel.Npgsql.Testing` | PostgreSQL database leases and xUnit fixtures | `SharedKernel.IntegrationTesting` |
| `SharedKernel.Testing.Contracts` | Contract test marker and trait contracts | No SharedKernel package |

Projects under `tests/` that are not packable (`SharedKernel.Testing.Packaging`,
`SharedKernel.Testing.Integration`, `SharedKernel.Testing.Scenarios`, `SharedKernel.Testing.System`,
`SharedKernel.Aspire.Hosting.Umami.Testing`, `SharedKernel.Redis.Testing`, and `SharedKernel.TestServices.Host`) serve this repository's own suites and are not part of the public surface. Assertion
packages never depend on a browser, web, or database package, so a consumer takes only the assertions it uses.

## Test types and project names

A suite has the type of what its tests run. The type is the last segment of the project name.

| Type | What the tests run |
| --- | --- |
| `Unit` | The types of one project, called directly. Temporary files and fakes are part of a unit test. |
| `Component` | A project composed in process with its framework or collaborators: a request pipeline, a service container, an in-memory database, an Aspire model, a command line with its engine, or a child process and a loopback double that the test supplies |
| `Integration` | The real infrastructure that a project adapts, such as a database, a container, a file store or an external service |
| `Contract` | A published artifact as a consumer receives it, such as a packed package |
| `System` | A running application from the outside, such as a page in a browser |
| `Architecture` | The structure of the repository or of its code |

A suite takes the wider type when a substantial part of its tests needs it. A few composed tests do not change a unit
suite; they carry their own `TestScope`.

One project has one SUT and one type and is named `<SUT>.Tests.<Type>`. Split a suite that covers several. A suite whose
seams belong in one executable, because they share a fixture, a sample application or a guard, states why in
`sharedExecutableReason` of the [test inventory](../.config/test-taxonomy.json). It takes the SUT of its first seam, and
ends in the type only when every seam has the same one. `verify-test-taxonomy` checks the names; see the
[command reference](../tools/SharedKernel.RepoConfig.Tool/README.md#test-taxonomy).

## Test project ownership

Every packable project under `src/SharedKernel` has a test project in its reference closure: a project under `tests/` that
references `xunit.v3.mtp-v2` and reaches the source project through `ProjectReference` items. Application-level execution
never substitutes for that coverage. The convention tests in `tests/SharedKernel.CI.Tool.Tests/Conventions` fail when a
packable project has no such test project and no entry in the reviewed exception list of
`TestOwnershipConventionTests`, and when an exception names a project that a test project reaches.

| Kind | Direct owner | Also required |
| --- | --- | --- |
| Library | A `SharedKernel.<Name>.Tests.<Type>` project that exercises its public behavior | Public API baselines |
| Provider module (PostgreSQL, ClamAV, K6) | A test project that runs against the real provider or its Aspire resource | The shared service rules in [development guidance](development.md#shared-test-services) |
| Analyzer | `SharedKernel.<Name>.Analyzers.Tests.Unit` with diagnostic and no-diagnostic cases | Repository convention tests for the package layout |
| Source generator | `SharedKernel.<Name>.SourceGenerator.Tests.Unit` with snapshot and hint-name assertions | A package-consumption test that builds a fresh project from the packed package |
| Code fix | `SharedKernel.<Name>.CodeFixes.Tests.Unit` with before and after sources | Code-fix runner coverage where the fix ships in a testing package |
| Package-consumption test | A test project such as `SharedKernel.Mediator.Tests.Contract` that restores packed packages from a local feed | No CI lane unless its runtime justifies one |

A generator that ships inside another package, such as the results generator inside `PandaBear.SharedKernel.Results`, is not
packable and keeps its own `SourceGenerator.Tests.Unit` project. A packable project with no test project in its reference closure needs a
reviewed exception, with its reason beside the exception in `TestOwnershipConventionTests`.
