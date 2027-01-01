# Package development and validation

Install the SDK pinned in `global.json`. Provider integration tests require a working container runtime; NativeAOT checks also require the platform
native build toolchain.

Analyzer and source-generator packages retain the Roslyn 5.12 compiler API baseline, the compiler of .NET SDK 11.0.101, which every consumer
needs to target .NET 11, so consumers do not have to move to a newer SDK than the one their target framework requires. The repository SDK and runtime dependencies can advance independently of that compiler compatibility floor.

```sh
dotnet restore SharedKernel.slnx --locked-mode
dotnet build SharedKernel.slnx -c Release --no-restore
dotnet test --solution SharedKernel.slnx -c Release --no-build --no-restore
```

Coverage uses the MIT-licensed `coverlet.MTP` extension, which every test project references, so `dotnet ci run
--coverage` gets a Cobertura report from each selected test project. To collect Cobertura for a project, run:

```sh
dotnet test --project tests/SharedKernel.HttpClients.Tests.Unit/SharedKernel.HttpClients.Tests.Unit.csproj -c Release --no-build --no-restore --coverlet --results-directory TestResults/coverage
```

`tests/testconfig.json` defines the coverage filters and is copied beside test executables. It excludes test assemblies, migrations, intermediate and
generated source files, and explicitly marked generated/excluded code. Compiler-generated async and iterator code remains measurable. It records
one hit for each location (`singleHit`): the coverage gate only asks whether a line was hit, and counting every hit made the tests that run
managed cryptography about ten times slower. Coverlet
measures instrumented managed modules in the test process; separate application/container processes are not covered automatically. Selected-project
reports are evidence for those projects, not whole-repository coverage trends. Pull requests must cover at least 90% of their changed executable lines and conditions in `src` and `tools`; this is not a whole-repository threshold. `dotnet ci coverage verify` enforces it in the `coverage-gate` job of `ci.yml` from the `coverage` section of `.config/sharedkernel-ci.json`.

Build gates retain SDK analyzers (`AnalysisMode=All`), SharedKernel analyzers, warnings as errors, public API checks, dependency vulnerability auditing,
and package-consumption checks. No remote analysis upload or proprietary coverage collector is required.

`SharedKernel.CI.Tool` packs as the `dotnet ci` tool and also builds from a cone sparse checkout of `src` and
`tools`, before a candidate exists. Selection follows `.config/sharedkernel-ci.json`: it selects the test projects that depend on the
changed projects, writes one solution filter per test slice, and selects every test project when history, a path, or a
reference is uncertain. A library or tool change selects only the test projects that depend on it, and still runs the
candidate job, which packs and consumes every package. Full runs happen nightly; selection reasons are retained in CI.

```sh
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- select --base <base-object-id>
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- run --slice library
```

Commit changes before creating candidate evidence. Candidates receive unique ordered prerelease versions and are never overwritten.
`SharedKernel.Versioning.Tool` validates APIs, packs once, records the library revision and SHA-256 package hashes, then audits the packages that
every packed tool carries (its `*.deps.json`; `dotnet tool install` runs no NuGet Audit), installs every packed tool
and runs each command that its package declares with `--help`, and checks isolated package restore, locked restore, build, run, generators, and optional NativeAOT once per `--framework <tfm>` (repeatable; default: the `RepositoryTargetFramework` of the root `Directory.Build.props`),
recording the consumed frameworks in the manifest.
Candidate manifests mark unavailable consumer, baseline, and platform evidence as pending.

```sh
dotnet run --project tools/SharedKernel.Versioning.Tool -c Release -- validate-candidate --aot
dotnet run --project tools/SharedKernel.Versioning.Tool -c Release -- consume-candidate --candidate <candidate.json> --aot
```

Candidate packages and their manifest can be copied together to another machine; consumption regenerates configuration for the current feed location.
A consumer repository records its compatibility with a candidate by running its own build and tests on a clean clone of its committed revision
with `dotnet release verify-consumer --candidate <candidate.json> -- <command>...`; the
[Versioning tool README](../tools/SharedKernel.Versioning.Tool/README.md#candidates) describes the checks and the evidence.
Linux and Windows consume the same hashed artifacts before stable promotion. Repository and Source Link metadata target the public repository; candidate validation records source and symbol evidence separately.

The canonical GitHub `main` build records every packed symbol archive in `symbols.sha256` during candidate creation.
Before artifact retention, it verifies Source Link using that inventory so any archive lost after creation fails verification.
The artifact retains the inventory and `source-link-report.json` for the exact manifest. The check also covers the
first-party portable PDBs bundled in the Packages and Versioning tools. Verify the symbol inventory and its hashes
against the downloaded artifact and check the report's manifest and revision before the separately authorized prerelease
step. The Versioning tool can repeat the archive check offline.

## Lock files

Lock files exist to make restores reproducible for the projects that build, test, and run in CI: tests, tools, samples, and benchmarks. A
lock file is not packed and does not constrain consumers, so a library under `src` keeps one only when it is needed for the repository's
dependency snapshot to list every package version. Retention is minimal: tests, tools, samples, and benchmarks always keep their lock
files; the libraries under `src` are walked in ordinal path order, and a library is retained only when its lock has a package version
(an `Id@Version` pair) that no already-retained project locks. A second pass then drops a retained library when the other retained locks
cover all of its pairs, one at a time in the same order, until none can be dropped. The result is deterministic but order-dependent (of
two libraries that cover each other, the one that sorts first stays), and the union of the retained locks equals the union of all locks,
so no package leaves the dependency snapshot. Every other library under `src` is lock-exempt: it is listed in `lockExemptProjects` of
`.config/sharedkernel-repo.json`, sets `<RestorePackagesWithLockFile>false</RestorePackagesWithLockFile>` in its project file (NuGet reports
NU1005 for a lock file next to a project with the property false), and has no `packages.lock.json`. NuGet.Config and
`Directory.Build.props` still enable locking for every other project. A new project is locked until you opt it out.
`dotnet release verify-lock-coverage` keeps the list, the project files, and the lock files consistent, and fails when a retained library
is fully covered by the other locks (so the retained set is stable) or when the restored assets of an exempt library hold a pair that no
committed lock resolves; `LockFilePolicyConventionTests` adds that only libraries under `src` may be exempt.

To change the policy after a dependency update, restore with locks for every project to see each library's pairs
(`dotnet restore SharedKernel.slnx --force-evaluate -p:RestorePackagesWithLockFile=true`, then discard the locks of the exempt libraries),
apply the rule above, then update the list, the property, and the lock files together. The dependency snapshot then writes no manifest for
an exempt library and still lists its packages through the retained locks. `dotnet release prepare-release` reads the restored
`obj/project.assets.json` of an exempt library for the SBOM and fails, naming the project and package, when it resolves a package version
that no committed lock file resolves; the remedy is to remove the project from the list, delete the property, and restore to create its lock
file. Run it after a restore of the solution.

The build job of the validation workflow enforces the same rule on every run that builds: after a locked restore of the whole
solution and a build of it, or, on a run without full validation, of the selected quality filter (`quality.build.slnf`), `dotnet release verify-lock-coverage` reads the restored assets of every lock-free library and
fails, naming `project: package@version`, for a pair that no committed lock resolves, or when a lock-free library has no restored assets.

## Central package versions

Every package version is declared in `Directory.Packages.props`. Project files reference packages without a version,
and `CentralPackageVersionOverrideEnabled` is `false`, so NuGet rejects a `VersionOverride` at restore. When a group of
projects needs another version than the rest, `Directory.Packages.props` declares both versions as conditional
`PackageVersion` items, as the
[central package management documentation](https://learn.microsoft.com/nuget/consume-packages/central-package-management#using-different-versions-for-different-target-frameworks)
does for target frameworks, and the project sets the property that selects its version. Items evaluate after every
property, so the condition sees properties that the project file sets
([MSBuild evaluation](https://learn.microsoft.com/visualstudio/msbuild/build-process-overview#evaluation-phase)).
Write each condition as one `'$(Property)' == 'value'` or `'$(Property)' != 'value'` comparison: package consumption reads
only that shape, and the samples it consumes set no selector property, so they get the `!= 'true'` versions (see the
[Versioning tool README](../tools/SharedKernel.Versioning.Tool/README.md#candidates)).

| Property | Version | Why |
| --- | --- | --- |
| `UseXunitV3PackageFloor` | xUnit v3 4.0.0 | The packed xUnit extensions, `PandaBear.SharedKernel.Testing.Xunit` and `PandaBear.SharedKernel.Testing.Assertions`, keep 4.0.0 as their lowest supported xUnit v3 dependency, while the tests run the current version. |
| `UseSdkMSBuildStringTools` | `Microsoft.NET.StringTools` 18.12.2 | The code-fix runner and its MSBuild workspace load the SDK's MSBuild at run time and compile against its StringTools; the Aspire test hosts keep their transitive 18.9.6. |
| `UseNet10SdkRoslyn` | `Microsoft.CodeAnalysis.CSharp` 5.9.0 | When the repository builds for .NET 10, the Results generator compiles against a Roslyn that the .NET 10 SDK compiler loads. |

`dotnet repo verify-msbuild-overrides` runs in the build job of the validation workflow and fails on a version on a
`PackageReference`, or a `NoWarn` without an explaining comment directly above it; see the
[repo tool README](../tools/SharedKernel.RepoConfig.Tool/README.md#msbuild-overrides).

`dotnet repo verify-analyzer-policy` runs in the same job and keeps the rules of the `analyzerPolicy` section enforced, here
every `SK*` rule: no lowered severity, `NoWarn`, `#pragma warning disable`, `SuppressMessage`, disabled analyzer run, excluded analyzer asset, missing catalog or generated-code disguise; see the
[repo tool README](../tools/SharedKernel.RepoConfig.Tool/README.md#analyzer-policy). The root `Directory.Build.props` gives every project every analyzer of
this repository. Teach a rule a legitimate shape instead of suppressing it; `exceptions` names the few cases that remain, each with a
reason. Rules that must never be hidden are marked
`NotConfigurable` in their analyzer, which already makes the compiler ignore `NoWarn`, severity settings and `#pragma warning`.

## Type placement

Put a type in the package nearest to its callers and its subject. A package with no dependencies is not a home for a type just
because the type has none either: a reader looking for an object-storage or SQL rule looks in the object-storage or Entity Framework
Core package. `SharedKernel.InputNormalization` holds generic text and number normalization, such as sanitizing, folding, escaping and
printable text. `SharedKernel.Domain` holds the base modeling contracts (`ValueObject`, `IIdentified<TId>`, `IEntity<TId>`), and
`SharedKernel.BuildingBlocks` holds the reusable value objects built on them. Do not add a provider, such as Npgsql, or an ORM to a
package that has none, only to give a type a home. When no existing package fits without such a dependency, leave the type where it
is and record the options in an issue: a new package, such as `SharedKernel.PostgreSql` for provider-free PostgreSQL rules, needs the
owner's decision. Moving a public type changes its namespace, which
follows the project, so it is a breaking (`!`) change that lists the old and new type in the pull request.

## Internal visibility

`InternalsVisibleTo` names only test assemblies. A grant to another library, a tool or a host is a hidden contract between separately
versioned packages: a consumer can combine versions whose internals no longer match, and the public API baselines never see the shared
members. `SKSTYLE030` in `PandaBear.SharedKernel.Style.Analyzers` reports such a grant, from an `<InternalsVisibleTo Include="..." />` item or
an `[assembly: InternalsVisibleTo("...")]` attribute, and the build fails on it. When two projects need the same code, choose one of:

- a documented public API of the owning package, with its `PublicAPI.Unshipped.txt` entries and README, when the code is a contract that
  other callers can use too, such as `ContextKeyedDefaultServiceCollectionExtensions` in `SharedKernel.EntityFrameworkCore`;
- the code moved to its only user, such as the authentication and rate-limit event reporters, each in the package whose events it reports;
- a small internal source file linked into both projects with `<Compile Include="..\Owner\File.cs" Link="File.cs" />`, for constants and
  helpers without a contract of their own, such as `TelemetryGuard.cs` and `IntegrationEventEnvelopeConstants.cs`.

Do not make a large internal surface public only to satisfy the rule. A test assembly matches `*Tests` or `*.Tests.*`;
`DynamicProxyGenAssembly2`, which mocking libraries emit, is allowed too. The repository `.editorconfig` also allows the shared test-service
host and the recovery test support in `tests/`, which are built with the tests and never packed; see the
[analyzer README](../src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle030) for the option.

## Provider packages

Neutral capability packages reference no provider SDK: no Entity Framework Core, Npgsql, Dapper, Redis, broker or storage SDK, telemetry
exporter, or consumer infrastructure. A provider adapter is a separate package named for the capability first and the provider second,
`SharedKernel.<Capability>.<Provider>`, such as `SharedKernel.EventSourcing.Npgsql`, `SharedKernel.AspNetCore.RateLimiting.Redis`, or
`SharedKernel.Domain.EntityFrameworkCore` when EF Core itself is the boundary; it may reference its neutral contracts and the SDKs its
current integration needs. `LibraryBoundaryTests` in `tests/SharedKernel.CI.Tool.Tests` enforces the dependency and naming rules. Add an
adapter only for an existing neutral contract, a real integration use case, and an independent test boundary; do not create speculative
adapters or umbrella provider packages. The host owns provider configuration, authentication, retry and timeout policy, schemas,
migrations, read models, retention, and operational decisions.

## Persistence mapping

Domain packages do not reference Entity Framework Core. Infrastructure adapters own model configuration, backing fields, value converters,
and materialization; reusable mechanics live in provider packages such as `SharedKernel.Domain.EntityFrameworkCore`, and consumers own
contexts, schemas, migrations, and transactions. Let EF Core bind scalar values through a constructor whose parameters map to configured
properties, and keep a private parameterless constructor only where navigations, owned values, or collections are set after construction.
Do not hide `CS8618` with blanket `null!` initializers or a generator; scope any unavoidable suppression narrowly under the
[warning policy](ci/warning-policy.md).

## Package requirements

Every packable project sets `PackageId` (`PandaBear.` plus the project name), `PackageTags`, and `Description`, ships a `README.md` next to the
project file, and packs it through `PackageReadmeFile`. `Directory.Build.props` supplies the MIT license expression, the repository URL, type,
and `PublishRepositoryUrl`, so packed metadata and Source Link data come from one place. Libraries whose project name starts with `SharedKernel.`
also pack a `snupkg` symbol package; Roslyn components (`IsRoslynComponent`) are excluded from symbol packages. Repository
convention tests in `tests/SharedKernel.CI.Tool.Tests` fail the build when a packable project misses any of these. Packed `.nuspec` files record the repository commit through the SDK's Source Link support, with no extra package.

A package that sets MSBuild properties for its consumers packs a `.props` file next to its project file as
`buildTransitive/<PackageId>.props`, so a project that references the package only transitively also imports it, and sets
each property only when the consumer has not. `PandaBear.SharedKernel.OpenApi` does this for `OpenApiGenerationEnvironment`.

Every package builds one target framework, so package validation is off. A package with several frameworks would set `EnablePackageValidation`; without `PackageValidationBaselineVersion` it runs only the compatible-framework check (CP0002). The baseline validator stays off: it compares a package with a previously released stable version, and no stable version exists while all packages are preview. Set `PackageValidationBaselineVersion` when the first stable release is authorized.

## Analyzer, code-fix and source-generator projects

A project that sets `IsRoslynComponent` builds under the Roslyn authoring rules. `src/Directory.Build.targets` sets
`EnforceExtendedAnalyzerRules` and references `Microsoft.CodeAnalysis.Analyzers` for each of them, so a project file names neither.

- No project exempts itself from an `RS` rule. The one reviewed exemption is the check of the testing code fix that a helper file
  already exists on disk (RS1035): a code fix runs in the editor or the code-fix runner, and without the check it would overwrite a
  file that the project does not compile.
- A code fix writes the line ending of the document it changes, never `Environment.NewLine`.
- Every descriptor has a help link (RS1015 is a warning) of the form
  `https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/<project>/README.md#<id in lower case>`.
  `<project>` is the analyzer or generator project whose README documents the rule.
- That README has a heading that is the rule ID alone, such as `## SKDOM001`, and a table row
  ``| `SKDOM001` | Warning | ... |`` whose second cell is the default severity of the descriptor: `Error`, `Warning`, `Info` or
  `Hidden`, optionally followed by a qualifier after a semicolon (`Warning; requires catalog`). Every rule of this repository is at least a
  warning by default.

The files in `tests/Shared/RuleDocumentation` check the link, the heading and the table row. `tests/Directory.Build.props` compiles
them into every `*.Analyzers.Tests.Unit` and `*.SourceGenerator.Tests.Unit` project, where they read the descriptors of the
assembly under test, so a new rule fails the unit tests of its project until its README documents it.

## Source generator packages

Source generators follow one contract:

- The package has a README that describes its diagnostics and generated output.
- Generated C# starts with the exact line `// <auto-generated />` (with a space before `/>`) followed by `#nullable enable`.
- Hint names end in `.g.cs`. A generator with one output per run uses a constant; a generator with one output per input type derives the name only from that type's metadata name. The generator emits sources and diagnostics in ordinal order so output is deterministic.
- Generated code carries no source or input attribution: no timestamps, absolute paths, machine names, or tool versions. The hint name and the generated type names identify the generator and the input type, so the same inputs always produce the same bytes.
- Each generator owns one diagnostic ID prefix: `AUDIT` (audit trail), `SKMDL` (domain models), `SKMED` (mediator), `SKMSG`
  (integration events), and `SKPRX` (call proxy). A generator that reports no diagnostics, such as the results error catalog, has no prefix.
  Shipped and unshipped IDs go in `AnalyzerReleases.Shipped.md` and `AnalyzerReleases.Unshipped.md`.
  Every analyzer and generator project includes both files as `AdditionalFiles`, empty when it declares no diagnostics: the Roslyn
  release tracking rules (RS2000 to RS2008) check rule IDs only when both files are present. A code-fix project declares no
  diagnostics and carries neither file. Nothing has shipped, so every `AnalyzerReleases.Shipped.md` is empty and every rule is listed in
  `AnalyzerReleases.Unshipped.md`.
- A generator that ships MSBuild assets adds them under `buildTransitive`. Only the mediator generator does; the others need none.
- Public generated API is documented or internal.
- Every generator has a package-consumption test that restores the packed package, builds a fresh project, and finds the generated file by its hint name: mediator and integration events in `SharedKernel.Mediator.Tests.Contract`, domain, results and call proxy in `GeneratorPackageConsumptionTests`, and audit trail in `SharedKernel.AuditTrail.SourceGenerator.Tests.Unit`. The results generator ships inside `PandaBear.SharedKernel.Results` and the call proxy generator inside `PandaBear.SharedKernel.Testing`, so a consumer references that package alone; neither generator has a standalone package.
- Each generator's tests assert the hint names of the files it emits, so a rename fails a test.

Convention tests check the README, the generated-file header, and `#nullable enable` for every generator project.

## Package-consumption tests

`tests/SharedKernel.Testing.Packaging` holds the generic helpers: `NuGetPackageBuilder`, `DotNetCli`, and
`PackageConsumptionWorkspace`, which writes consumer projects that restore only from a local feed. Put code in that project when it knows
nothing about one package. Add a package-specific consumer test project, such as `tests/SharedKernel.Mediator.Tests.Contract`, when a
package needs its own feed contents, consumer project templates, or assertions on generated output; it creates workspaces from its feed
fixture and keeps those templates and assertions to itself. Add no CI lane for such a project unless its measured runtime justifies one.

For setup, coding, and NativeAOT prerequisites, see [development guidance](development.md). For preview versions and candidate policy, see [release policy](release-policy.md).
