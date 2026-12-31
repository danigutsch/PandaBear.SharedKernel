# Development and quality

Install Git and the exact .NET SDK in `global.json`; SDK roll-forward is disabled intentionally. Every project builds the .NET version set by `RepositoryTargetFramework` in the root `Directory.Build.props`; see [.NET versions and target frameworks](dotnet-multi-targeting.md). From a fresh clone, run `bash setup-dev.sh` on Linux or `pwsh -File setup-dev.ps1` on Windows. These scripts restore locked dependencies and build Release without accessing an application checkout. No global Git configuration, Node installation, or sibling repository is required.

Run the complete tests with `dotnet test --solution SharedKernel.slnx -c Release --no-build --no-restore`. Integration tests require Docker or a compatible working Podman runtime. Keep parallel test modules enabled; inspect container diagnostics rather than masking startup or cleanup errors. NativeAOT consumption needs the platform native compiler/linker: install the SDK's supported C++ build prerequisites on Linux and Visual Studio C++ build tools on Windows.

Run `dotnet format SharedKernel.slnx --verify-no-changes --no-restore`, then `dotnet run --project tools/SharedKernel.Documentation.Tool -c Release -- verify --config docs/architecture/generated-diagrams.json`, `dotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release -- verify-links --root .`, which checks the local links, anchors, and issue references of the documentation files that the `links` section of `.config/sharedkernel-repo.json` selects, and `dotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release -- verify-references --root .`, which fails when a tracked text file that the `references` section selects references an issue or pull request. Repository files state durable facts instead of citing issues or pull requests; an exclusion names the files and the reason, and only files whose content is the input or output of a feature that reads or writes issue references, or vendored files, qualify. Hosted quality checks validate formatting, generated diagram drift, documentation links, and issue references on clean checkouts, and lint Markdown with the pinned `DavidAnson/markdownlint-cli2-action` and `.markdownlint-cli2.jsonc`. Where Node is installed, `npx markdownlint-cli2@0.22.1` (the version that action bundles) with the globs of the workflow's Lint Markdown step runs the same lint locally. Repository validation selects complete test projects; nightly runs cover all projects. Package CI builds immutable artifacts on Linux and consumes those same hashed packages on Windows, including NativeAOT.

Use file-scoped namespaces, nullable references, four spaces, one top-level type per new file, and XML documentation on public APIs. Do not append `Async` to methods. Declare extension members as classic static extension methods: a C# `extension(...)` block compiles to a nested type, which CA1034 reports in a public class, and CA1034 stays a warning. A block is for a member that a classic method cannot express, such as an extension property, in a class that is not public, as the call proxy generator emits. Declare a method that returns another call's task `async` and await it (`SKSTYLE021`); a method that returns the task directly is missing from stack traces, throws synchronously, and leaves its `using` and `try` scopes early. Grant `InternalsVisibleTo` only to test assemblies (`SKSTYLE030`); the repository `.editorconfig` also allows the shared test-service host and the recovery test support, which are test infrastructure that is never packed. See [package development](package-development.md#internal-visibility) for that exception and for how two projects share code instead. Preserve warnings-as-errors, vulnerability auditing, public API validation, authorization, validation, privacy, and meaningful regressions. Prove actionable behavior gaps with failing tests before production changes. Prefer existing .NET tools and platform APIs; review any new dependency, including transitives.

The [production C# metrics policy](ci/code-metrics.md) describes the repository quality gate, baseline by project role, and advisory cohesion review.

## Clone, build, and test

Install the .NET SDK pinned in [global.json](../global.json), then clone and build:

```sh
git clone https://github.com/danigutsch/PandaBear.SharedKernel.git
cd PandaBear.SharedKernel
bash setup-dev.sh
```

On Windows, run `pwsh -File setup-dev.ps1` instead. Run the tests with:

```sh
dotnet test --solution SharedKernel.slnx -c Release --no-build --no-restore
```

Provider integration tests need Docker or a compatible Podman runtime. NativeAOT checks also need the platform's native build tools; see the prerequisites above.

The libraries favor typed APIs and existing source generators over runtime reflection where practical. AOT and trimming support depend on the package and its providers; check the package README for its supported boundary.

## Shared test services

Every service that tests need runs once per test run, and every test assembly that needs it borrows that one instance;
a service can consist of several containers. The host runs PostgreSQL, Redis, an Umami website, Forgejo and site recovery fixtures, and paired Syncthing peers. Umami and Forgejo use separate databases on the same PostgreSQL server. No kind of container gets a CI slice or a convention
exception of its own.

The preview workflow runs its prebuilt solution under the same service host, so the preview SDK validates every test project against one set of services.

Each service has a helper that its test assemblies reference, and the helper reads one environment variable:

| Service | Helper | Variable | Test assemblies |
| --- | --- | --- | --- |
| PostgreSQL server | `tests/SharedKernel.Npgsql.Testing` | `SHAREDKERNEL_TESTING_POSTGRESQL_CONNECTION_STRING` | `SharedKernel.Npgsql.Tests`, `SharedKernel.ChangeSignals.Npgsql.Tests.Integration`, `SharedKernel.EventSourcing.Npgsql.Tests.Integration`, `SharedKernel.EntityFrameworkCore.Tests`, `SharedKernel.UmamiRetention.Tests.Integration` |
| Redis server | `tests/SharedKernel.Redis.Testing` | `SHAREDKERNEL_TESTING_REDIS_CONNECTION_STRING` | `SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration` |
| Forgejo repository recovery | `tests/SharedKernel.Aspire.Hosting.Forgejo.Testing` | `SHAREDKERNEL_TESTING_FORGEJO_RECOVERY_CONNECTION` | `SharedKernel.Aspire.Hosting.Forgejo.Tests.Integration` |
| Site recovery | `tests/SharedKernel.ServiceRecovery.Testing` | `SHAREDKERNEL_TESTING_SITE_RECOVERY_CONNECTION` | `SharedKernel.ServiceRecovery.Tests.Integration` |
| Syncthing peers | `tests/SharedKernel.SiteAppHost.Testing` | `SHAREDKERNEL_TESTING_SYNCTHING_CONNECTION` | `SharedKernel.SiteAppHost.Tests.Integration` |
| Umami website | `tests/SharedKernel.Aspire.Hosting.Umami.Testing` | `SHAREDKERNEL_TESTING_UMAMI_CONNECTION_STRING` | `SharedKernel.Aspire.Hosting.Umami.Tests.Integration` |

The assemblies stay separate. Each fixture starts nothing until a test needs its service, and then:

- When the variable holds a value, the assembly borrows the service that another process owns. It never starts, stops, or
  replaces it. A PostgreSQL assembly creates and drops only its own isolated databases; the Umami test only sends page
  views to the website and reads them back. A value that is present but malformed fails on first use with a message that
  names the variable, never one that repeats the value. A PostgreSQL server that does not accept a connection fails on
  first use too, once for the assembly: the failure is cached, so a server that accepts connections and never answers
  costs one connection timeout, not one per test. A set variable never falls back to an instance of the assembly's own,
  because that would hide a broken owner and start a second instance.
- When it is absent or blank, as in a plain `dotnet test --solution SharedKernel.slnx -c Release --no-build
  --no-restore`, the assembly starts an instance of its own through Aspire on first use, once for the assembly, and stops
  it when its tests end. A test that needs no service starts no container, so a complete local run starts one instance per
  assembly that needs one, including an isolated database server for each standalone Umami or Forgejo fixture.

CI shares one instance of each instead. `.config/sharedkernel-ci.json` lists the test projects of the `services` slice and
gives it a `service`: the project `tests/SharedKernel.TestServices.Host`, which composes every service with its helper.
`dotnet ci run --slice services` starts that host after the build. The tool looks up the selected projects in `service.projectVariables` and passes the union of their output names to the host.
The host starts the required services. Umami creates the website `site` through `AddWebsite`. The Forgejo fixture captures a private Git repository and restores it into a second Forgejo instance. Its test process reads the blob through the protected API using the temporary credential passed by the host.
It writes the file that `SHAREDKERNEL_TESTING_SERVICES_READY_FILE` names, one `NAME=value` line for each variable that the
selected projects request, and the tool hands each value to the test run alone through its variable. After the
tests the tool closes the host's standard input, which makes the host remove its containers. The host's output is in
`service-services.stdout.log` and `service-services.stderr.log` beside the other logs of the slice's evidence, and no value
is in a log. The [CI tool README](../tools/SharedKernel.CI.Tool/README.md#services) describes the protocol. Parallel test
modules stay enabled, so the slice's assemblies can use the shared services concurrently.

The PostgreSQL and Redis servers must start, or the host exits 1 without a ready file and the slice fails before its tests. Umami
must not hold back the tests that need only PostgreSQL: when it does not start within five minutes, or its website cannot
be set up, the host writes why to standard error and hands over `Unavailable` as the Umami value, so the PostgreSQL tests
run and the Umami tests fail with a message that points at that report. The slice's `readyTimeoutSeconds` of 600 outlasts
both waits.

To run the slice as CI does, with a working container runtime:

```sh
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- select
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- run --slice services
```

`select` without `--base` selects every test project and writes the plan to `TestResults/selection`. `run` restores and
builds the slice, runs the host, runs the selected test projects with the values, and stops the host. The evidence is in
`TestResults/selection/execution-services`. A change under `tests/SharedKernel.TestServices.Host` selects every project in the services slice
through `selection.testPaths`, because only `SharedKernel.Npgsql.Tests` references the host. So does a change to
`ServiceHost.cs` or `ServiceConfiguration.cs` in `src/SharedKernel/SharedKernel.CI`, which also selects the CI tests, because only a run
through the real tool and host proves the start, the hand-over, and the stop of the services.

A path that matches both a `selection.documentation` pattern and a `selection.testPaths` rule stays documentation for the build and
the slices, and selects the test projects the rule names, so a consumer can mark `docs/*` as documentation and still run one
architecture project for `docs/OBSERVABILITY_*.md`.

A new shared service follows the same pattern: a helper with a borrow-or-start fixture that reads one variable, the
service composed in the host, and its variable and test projects added to the `services` slice. The conventions in
`CiConfigurationConventionTests` keep that true: every variable that a slice service hands over is read by a helper, every
test project that references a helper runs in the slice whose service hands over its variable, and every hosted test
project (one that references `Aspire.Hosting.AppHost`) runs in a slice with a service and borrows from it, so CI never starts a
second instance of a shared service.

The hosted test projects and the service host use the standard .NET SDK with the `Aspire.Hosting.AppHost` package; Aspire 17
made `Aspire.AppHost.Sdk` obsolete. An Aspire 17 C# AppHost takes DCP and the dashboard from the Aspire CLI bundle instead of
NuGet packages, so no lock file records them. `AspireCliInvocationMode` is `DnxPinned` in `Directory.Build.props`: when
`~/.aspire` holds no bundle, the first build runs the Aspire CLI version paired with the package through `dnx` to install it,
which downloads the `Aspire.Cli` package from the configured NuGet source. The build accepts a bundle that an older CLI
installed, so after an Aspire upgrade refresh it with `dnx --yes aspire.cli@<version> -- setup --install-path ~/.aspire`.

## JavaScript tooling

This repository contains no tracked JavaScript/TypeScript sources and declares no ESLint or Node toolchain. Setup and CI use the pinned .NET SDK and explicit platform prerequisites. An inherited editor or Git-hook command requiring ESLint is not a library requirement; identify the effective hook/configuration and its exact error before changing lint scope. Do not add empty lint configuration or blanket ignores to hide an external invocation.

## NativeAOT prerequisites

Install the repository-pinned .NET SDK first. On Ubuntu, install the native compiler and compression development library with `sudo apt-get install clang zlib1g-dev`. On Windows, install Visual Studio 2022 or later with the **Desktop development with C++** workload and its default components. These are platform build prerequisites, not new repository package dependencies. Build NativeAOT on the operating system being validated; a Linux run does not prove Windows consumption.

These commands and workload requirements follow the [official NativeAOT prerequisites](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/#prerequisites), checked 2026-10-20. Other distributions require their own documented compiler/development packages.

## Status evidence

The repository-wide build badge links to the [main validation workflow](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml); it reports repository validation rather than per-package coverage or publication. Coverage is collected locally with `coverlet.MTP`; no hosted coverage service is configured. The `coverage-gate` job of the main validation workflow enforces 90% coverage of the changed executable lines and conditions of a pull request. Only test projects that own a source project count towards it: `X.Tests` and `X.Tests.<Type>` own `X` by name, and `coverage.ownership` in `.config/sharedkernel-ci.json` adds the exceptions, so a test project that merely passes through a library, for example by reusing a shared host, does not cover it. `SharedKernel.CI.Tool.Tests` is an explicit owner of `src/SharedKernel/SharedKernel.CI` as well as of the CI tool, because the end-to-end scenarios of the engine, including those of the coverage gate itself, run through the tool's command line there. The [component ownership map](ci/coverage-ownership.md) identifies the command suites that verify library behavior. Registry publication is deferred, so no version/publication badge may claim a public package exists. Add badges only when intended readers can access their actual evidence without credentials in URLs.

## Engineering review guidance

Document stable caller-visible guards, cancellation, and deliberate adapter failures using the [exception documentation policy](EXCEPTION_DOCUMENTATION.md). Review diagnostic enforcement and scoped exceptions using the [warning policy](ci/warning-policy.md). Review upstream Action SHAs and hosting/tool image digests using the [pin-update workflow](ci/pin-update-review.md).

## NativeAOT and reflection policy

Prefer NativeAOT and trimming compatibility where practical. Use explicit typed APIs, existing source generators, and supplied JSON metadata instead of runtime type discovery or reflection-based serialization when they meet the current use case. Do not add speculative generators or abstractions merely to avoid a small, justified use of reflection.

`src/Directory.Build.targets` enables `IsAotCompatible` by default for compatible target frameworks. Keep its analyzers enabled; an explicit opt-out must explain the actual dependency or host limitation beside the project setting. When reflection is necessary, preserve the required trim annotations and document the supported boundary. SDK compatibility analysis is not execution proof: validate promised NativeAOT behavior through packed consumers on each claimed platform and keep untested packages or scenarios explicit.

## Required automation coverage

Reusable repository automation lives in the C# CI, versioning, and documentation tools.
The two setup scripts are deliberately thin platform entry points: they anchor the working directory,
restore locked dependencies, build Release, and propagate failures before repository tools exist.
C# process tests exercise each native wrapper from an unrelated working directory, including paths
with spaces, successful execution, restore failure, and build failure. CI runs the contract tests on
Linux and Windows.

Workflow contract tests guard the active C# commands and their platform test wiring. Selection output
and candidate manifest discovery belong to the C# commands, with regression tests for failure paths.
A test pass does not imply line coverage of shell syntax; actual clean-checkout bootstrap and packed
candidate jobs provide integration evidence.

The hosted library and services jobs run `.github/ci/PrepareAge.cs` against their selected tests. When the secrets CLI tests or site recovery integration tests
are selected, APT downloads Ubuntu 26.04’s amd64 `age` package (1.2.1-1build1) and verifies its SHA-256 against
the pin from Ubuntu’s signed `resolute/universe` package index. `dpkg-deb` extracts it under the runner’s temporary
directory. Both `age` and `age-keygen` then run in the native browser and recovery tests. This uses no sudo or
system package installation. Local developers can run the same tests with the two programs on PATH. The additional
native SOPS cases run when `sops` is available. Ubuntu lists the binaries in its [age package inventory](https://packages.ubuntu.com/resolute/amd64/age/filelist).

When a candidate contains `PandaBear.SharedKernel.Secrets`, the Windows job runs a consumer against that exact
package. It checks that moving ciphertext preserves its bytes, a confirmed policy edit reaches disk, and a competing
edit survives when the pending save is refused.

## Mutation tests

Stryker.NET measures how well the tests catch changed behaviour. The `Mutation tests` workflow (`.github/workflows/mutation.yml`) runs it every Sunday at 01:17 UTC and on demand through `workflow_dispatch`, never for a pull request or a push, and not in forks. A planning job runs `dotnet ci plan-mutation-tests`, which lists one job per entry of `mutation.configFiles` in `.config/sharedkernel-ci.json`, or one per shard of a config that is split. Each job runs `dotnet ci run-mutation-tests --config <file>` with the `dotnet-stryker` version that `mutation.strykerVersion` pins and uploads `StrykerOutput/**/reports` and the run log as an artifact for 30 days. A last job runs `dotnet ci verify-mutation-score` over all reports: it writes the score, killed, timeout, survived, no-coverage, exempt, and static counts of each config to its job summary, and fails when a config has no complete result or scores below its entry in `mutation.minimumScores`. The `config` input of a manual run limits the run to one entry.

Every surviving mutant is to be killed by a test, or listed in `.config/mutation-exemptions.json` with the reason that no test can or should kill it. An exemption names the `file`, the `mutator`, the `original` source text, the `replacement`, and the `reason`; it takes that mutant out of the score, and `verify-mutation-score` fails when an exemption no longer matches a surviving mutant. `mutation.minimumScores` holds the lowest score that each config may have. Raise an entry when the score of its config rises, up to 100; never lower one to make a run pass. A config without an entry is reported only. The `thresholds.break` of the Stryker configs stays 0, because Stryker's own score counts static mutants.

A large project does not fit in one hosted job: the Inventory tool has about 20,000 mutants. `mutation.shardSourceLines` in `.config/sharedkernel-ci.json` is the number of source lines that one job mutates, 2,000 here. The tool counts the lines of the `*.cs` files of the project that a config mutates, leaves out the file names that the config's `mutate` excludes, and splits a larger project into as many shards as its lines need: the largest file first, each into the shard that is smallest so far. The shards therefore follow the code as it grows, and nothing names a file or a shard by hand. `dotnet ci run-mutation-tests --config <file> --shard <index>/<count>` runs one shard by passing its files to Stryker as `--mutate`; without `--shard` the whole config runs as one. A config whose `mutate` holds more than `**/*.cs` and exclusions such as `!**/AssemblyInfo.cs` is never split. The Inventory config leaves `concurrency` unset: Stryker then uses half the logical processors, so a four-core hosted runner runs two workers and a workstation uses its own size.

Run one project locally from the repository root. The first run installs the pinned `dotnet-stryker` under `TestResults/tools`:

```sh
dotnet run --project tools/SharedKernel.CI.Tool -c Release -- run-mutation-tests --config tests/SharedKernel.Results.Tests.Unit/stryker-config.json
```

For the files a branch changed, run the installed tool from the config directory with a diff base, such as `cd tests/SharedKernel.Results.Tests.Unit && ../../TestResults/tools/dotnet-stryker/<version>/dotnet-stryker --config-file stryker-config.json --since:main`. `--mutate "**/Name.cs"` limits a run to one file, and `--concurrency <n>` limits the workers when the machine is shared. Reports go to `<config directory>/StrykerOutput/<timestamp>/reports/`; that folder is git-ignored. Open `mutation-report.json` in the Stryker report viewer or read the ClearText table in the log: `Survived` and `NoCoverage` mutants name the lines whose behaviour no test pins. The score is (killed + timeout) divided by all mutants that are not ignored and did not fail to compile.

Stryker's MTP runner keeps one test host across mutants, and a static initializer runs once in a host, so a mutant in one is active only in a host that has not yet run that initializer, and stays active there for later mutants. The report marks such a mutant `static`. Its result belongs to whichever static mutant the host met first, so `verify-mutation-score` leaves every static mutant out of the score and counts them under `Static, not judged`. The runner also leaves a mutant that every test must assess `Pending` while it discovers a test that never runs, so a config whose test project has an explicit test names it in `test-case-filter`; `MutationWorkflowConventionTests` fails otherwise.

Reference figures with `dotnet-stryker` 5.2.0 on a 24-core workstation under heavy load from other jobs, at `--concurrency 6`. Every config and one Inventory shard of 1,736 mutants run to the end; the duration includes the build, the initial test run, and the per-test coverage capture. The score counts killed and timed-out mutants over all mutants that were tested or lacked coverage; the two analyzer rows and the `SharedKernel.ChangeSignals.Npgsql.Tests.Unit` row leave out static mutants, as `verify-mutation-score` does.

| Config | Score | Mutants | Minutes |
| --- | --- | --- | --- |
| `SharedKernel.AI.Agents.Mcp.Tests.Unit` | 93.12% | 189 | 0.9 |
| `SharedKernel.AI.Agents.Tests.Unit` | 88.76% | 418 | 2.5 |
| `SharedKernel.AI.Models.Tests.Unit` | 92.30% | 662 | 0.9 |
| `SharedKernel.BuildingBlocks.Tests.Unit` | 66.84% | 2,355 | 11.5 |
| `SharedKernel.ChangeSignals.Npgsql.Tests.Unit` | 100.00% | 180 | 0.6 |
| `SharedKernel.ChangeSignals.Tests.Unit` | 97.56% | 82 | 2.9 |
| `SharedKernel.Domain.Tests.Unit` | 84.00% | 25 | 2.0 |
| `SharedKernel.EventSourcing.Tests.Unit` | 54.29% | 35 | 1.4 |
| `SharedKernel.Idempotency.Abstractions.Tests.Unit` | 83.33% | 42 | 0.9 |
| `SharedKernel.Mediator.Analyzers.Tests.Unit` | 45.75% | 247 | 2.1 |
| `SharedKernel.Messaging.IntegrationEvents.CloudEvents.Tests.Unit` | 66.67% | 3 | 0.8 |
| `SharedKernel.Messaging.IntegrationEvents.Tests.Component` | 77.27% | 22 | 1.2 |
| `SharedKernel.Observability.Tests.Unit` | 50.99% | 202 | 1.4 |
| `SharedKernel.Results.AspNet.Tests.Component` | 78.13% | 32 | 1.0 |
| `SharedKernel.Results.SourceGenerator.Tests.Unit` | 54.79% | 219 | 1.6 |
| `SharedKernel.Results.Tests.Unit` | 53.83% | 483 | 2.5 |
| `SharedKernel.Sandbox.Containers.Tests.Unit` | 91.85% | 135 | 0.5 |
| `SharedKernel.Style.Analyzers.Tests.Unit` | 84.72% | 1,178 | 4.9 |
| `SharedKernel.Testing.Analyzers.Tests.Unit` | 81.36% | 1,202 | 5.1 |
| `SharedKernel.Inventory.Tool.Tests.Component`, one shard | 70.68% | 1,736 | 22.9 |

The config of `SharedKernel.Sandbox.Containers.Tests.Unit` leaves out `PodmanEnvironment.cs` and `PodmanSandbox.cs`: only the integration tests run them, because they need Podman. The config of `SharedKernel.ChangeSignals.Npgsql.Tests.Unit` leaves out `NpgsqlChangeListenerConnection.cs`, because the connection and its `LISTEN` commands need a PostgreSQL server and only the integration tests run them; the reconnect loop in `PostgreSqlChangeListener.cs` and `FailureFilter.cs`, a source file linked from `SharedKernel.Scheduling` that the loop calls, are mutated, because the unit tests run the loop on a connection without a database. The figures of this config and of the two `SharedKernel.AI` configs come from runs at their own `concurrency` of 2, as do those of the two analyzer configs, on a 16-core workstation. The figures of the two `SharedKernel.ChangeSignals` configs come from runs at their own `concurrency` of 2 on a 24-core workstation that other jobs shared; 13 of the 82 mutants of `SharedKernel.ChangeSignals.Tests.Unit` end in a timeout, which takes most of its time. A test host of an analyzer config holds 1 to 2.5 GB.

The whole Inventory tool scored 72.46% over 19,970 mutants in 90 minutes at 12 workers on the same machine class. A shard spends about 15 of its 23 minutes on the build, the initial test run of 4,120 tests, and the coverage capture, and 8 minutes testing mutants, so the shards cost about 15 minutes of fixed work each and run in parallel. A hosted runner has four cores and runs two workers: there a shard spends about 20 minutes on that fixed work and 2.5 to more than 5.5 seconds on each mutant, depending on the files. A shard of 2,000 source lines holds about 1,150 mutants and needs 1 to 2 hours there; a shard of 4,000 lines can pass the timeout. The job timeout is 240 minutes, inside the 6-hour limit. `mutation.shardSourceLines` is the only place to change the size of the shards.

## CI throughput and squash merging

The main ruleset requires `SharedKernel Validation` and `PR Metadata / Validate squash header`
from GitHub Actions. Use squash merging with a Conventional Commit PR title of at most
100 characters, preserve breaking-change notes in the PR body, and start a fresh branch
after merging. Registry publication is deferred.

The PR metadata workflow checks the title and breaking-change footers with the CI tool's
`verify-commit-message --event`. Its `--file` option checks a local commit message against the
same header and footer rules, as the
[CI tool README](../tools/SharedKernel.CI.Tool/README.md#verify-commit-message) describes.

Ordinary PR title/body edits run only the independent metadata workflow. Add `ci:rerun` to rerun the newest
`PR Metadata` and `SharedKernel validation` runs on the head commit; remove and reapply for another attempt using a human
or authorized app account. The `CI rerun` workflow does this, and no other label starts a run; see
[CI rerun](ci/reusable-workflows.md#ci-rerun).

A push of stacked pull requests can start two runs of a workflow on one commit, and the concurrency group can cancel the one
that the required check reads. The `Rerun cancelled duplicates` workflow reruns that run; see
[Rerun cancelled duplicates](ci/reusable-workflows.md#rerun-cancelled-duplicates). A run that a newer commit superseded, or that a
person cancelled alone, stays cancelled.

The source workflow selects test projects once with `dotnet ci select`, as `.config/sharedkernel-ci.json`
configures, then overlaps one `validate` job per test slice with selected test projects, which runs `dotnet ci run
--slice <name>`, source builds of the CI and RepoConfig tools from a `src` and `tools` cone checkout on Linux and Windows, and candidate
creation. A change to a project selects the test projects that depend on it; a change to a repository-wide build input
(`.config/sharedkernel-ci.json`, `*.props`, `*.targets`, `*.slnx`, `*.globalconfig`, `global.json`, `NuGet.Config`, or the
shared test configuration) selects every test project. A change to `.editorconfig`, the style and testing analyzers and code fixes, or the
style analyzer tests builds every project and runs the tests that depend on or read the changed file. A change to `.github` or to
another file of `.config` runs the test projects that `selection.testPaths` names for it. A `Directory.Packages.props` change that
only changes package versions builds every project and runs the test projects whose `packages.lock.json` changed. A project change normally runs candidate
packaging and consumption on both operating systems. A PR that changes only existing tracked benchmark C# files without
changing their modes can skip these three jobs when selection proves the comparison and selects no test slices. The benchmark,
source builds, and repository quality checks still run. Each candidate build uses a complete checkout. Repository quality runs
the governed literal check (`--explicit only`) against every library. The test projects that borrow a shared service share the
`services` slice, which runs one instance of every shared test service for all of them (see [Shared test services](#shared-test-services));
the `browser` slice runs the test projects that need a Playwright browser, which it installs first; the `library` slice runs
every other selected test project, split by `slices[].shardSeconds` into parallel shards of about equal measured test time when the selection is large (`dotnet ci record-test-durations` refreshes `.config/test-durations.json` from the evidence of a full run). The `windows` slice repeats on `windows-latest` the test projects that it lists, which are those of code with Windows access control lists, and the `macos` slice repeats on `macos-latest` those of the tools that set up a Mac. The changed-code coverage check counts the reports of all three systems. Linux and Windows consume the same candidate bytes
in parallel. Repository quality runs on every validation. A documentation-only change skips candidates, tests,
and full-solution bootstrap and formatting while every tracked build file is inert: no `Exec`, `UsingTask`, `ReadLinesFromFile` or `System.IO.File`, and no import except the SDK, the
parent `Directory.Build.*` file, or a tracked `.props` or `.targets` file below its own directory. Repository quality then builds only the
documentation and repository tools, checks generated-document drift and documentation links, and lints Markdown. Package READMEs, scripts, and uncertain inputs select
validation. Pull requests compare against the first parent of the tested merge commit, so changes that are already on `main` do
not count. A push to `main` compares against the commit before the push. Nightly runs and manual runs without `candidate_version`
select full validation. An unavailable or invalid comparison also selects full validation.

Keep the validation workflow eligible to run for every PR. Conditional jobs report their applicability to the aggregate,
which evaluates all job results even when a dependency fails or is skipped.
[GitHub required status checks](https://docs.github.com/en/pull-requests/how-tos/merge-and-close-pull-requests/troubleshooting-required-status-checks)

The repository allows only squash merging, uses the PR title and body as the default squash commit
message, deletes merged branches automatically, and defines the `ci:rerun` label.

Elapsed workflow times include queueing and postprocessing. Before claiming a CI speedup, compare
several runs of the same change class, such as documentation-only changes, and their per-phase
timings; one run is not evidence of a general speedup. CI uses standard GitHub-hosted runners.
The repository currently merges directly through the ruleset. A merge queue would require both
required check names to report successfully for the queue's separate `merge_group` event.
[GitHub merge queue guidance](https://docs.github.com/en/repositories/configuring-branches-and-merges-in-your-repository/configuring-pull-request-merges/managing-a-merge-queue)
