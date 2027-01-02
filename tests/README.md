# Library tests

Use the repository-pinned SDK and Microsoft.Testing.Platform runner. After the documented locked restore and Release build, run `dotnet test --solution SharedKernel.slnx -c Release --no-build --no-restore`. Run a single project with `dotnet test --project <path-to-csproj> -c Release --no-build --no-restore`; narrow local debugging with `--filter-class`, `--filter-method`, `--filter-namespace`, or `--filter-trait`. CI selects complete projects and nightly runs cover the full solution.

Provider integration tests require a working local container runtime. Preserve meaningful cancellation, persistence, cleanup, privacy, and boundary regressions. Do not cap test-module concurrency or mask cleanup errors. Analyzer/generator tests exercise compilations and emitted contracts; package consumers validate installed immutable artifacts separately from project-reference tests.

Coverage uses the existing `coverlet.MTP` extension; collection and its limits are documented in [package development](../docs/package-development.md). No hosted coverage percentage or service is implied. The two explicitly packaged test-support projects have their own package README files; ordinary test projects remain non-packable.

## Test taxonomy

The [test inventory](../.config/test-taxonomy.json) declares the owner and expected test types for tracked source and
tool projects. Each test suite declares the projects and seams it exercises and the applicable CI slice.
The [coverage policy](../docs/TEST_GUIDELINES.md) explains how to classify analyzer, generator, code-fix, package,
and provider tests, and [defines the test types](../docs/TEST_GUIDELINES.md#test-types-and-project-names). A suite is named
`<SUT>.Tests.<Type>`. A suite with several seams states why they belong in one executable.

Run the same check as repository quality after the Release build.

```sh
dotnet run --project tools/SharedKernel.RepoConfig.Tool -c Release --no-build --no-restore -- verify-test-taxonomy
```

Stage new files first so the Git index includes them. The [command reference](../tools/SharedKernel.RepoConfig.Tool/README.md#test-taxonomy)
describes the schema and the naming rule.

`SharedKernel.Aspire.Hosting.Forgejo.Tests.Integration` creates a private Git repository through a disposable Forgejo
instance. It reads the stored Git blob after restart and again through a second instance recovered from a logical
database dump and filesystem archive. In CI the services slice owns both Forgejo instances and their databases on the shared PostgreSQL server. The test receives a private loopback endpoint after the writer is stopped and its database is fenced. Standalone runs own their disposable containers. Both use the Docker or Podman CLI selected by Aspire. It also runs the issue and pull request stores of `SharedKernel.Repositories.Forgejo` against a seeded instance.

`SharedKernel.SiteAppHost.Tests.Component` loads both synthetic lab site files and checks resource placement, HTTP ports, database credentials and storage mounts in Aspire's model.

`SharedKernel.Branding.Tests.Unit` and `SharedKernel.Branding.AspNetCore.Tests.Unit` verify the revision rules of the branding projection, its
recovery fence, the event contract, the management client and the conditional endpoints in process; the stores run against PostgreSQL in
`SharedKernel.EntityFrameworkCore.Tests`.

`SharedKernel.AI.Agents.Mcp.Tests.Unit` selects tools against grants and talks to a Model Context Protocol server in the test process, through pipes. It starts no other server.
`SharedKernel.AI.Agents.Tests.Unit` runs agents with scripted answers of a model, real files and a fake sandbox. It contacts no model.
`SharedKernel.AI.Repositories.Tests.Unit` checks the settings for coding agents, the reading of issues and the pack `packs/agent-work`.

`SharedKernel.Markdown.Tests.Unit` checks heading anchors and fenced code.

`SharedKernel.AI.Models.Tests.Unit` checks requests, answers, provider lists, rules and routing against recorded answers. It contacts no provider.

`SharedKernel.Forge.Tests.Unit` checks what one round of the merge train decides, how statuses become a verdict, how a stack is read, the train and the
stack landing against a forge in memory, and the candidate build, the re-sync and the cascading rebase against temporary Git repositories.
`SharedKernel.Forge.Forgejo.Tests.Unit` checks the requests of the Forgejo provider and how it reads the answers. `SharedKernel.Forge.Tool.Tests.Component`
runs the `forge` command line in-process against queued answers of a forge.

`SharedKernel.GitHubApp.Tests.Unit` checks the app JSON Web Token, installation tokens, credential and token files and their modes, the commit reader against
temporary Git repositories, and the commit publisher and live verifier against a fake GitHub. `SharedKernel.GitHubApp.Tool.Tests.Component` runs each
command in process against the same fake. Neither contacts GitHub.

`SharedKernel.Sandbox.Containers.Tests.Unit` checks the Podman options a command leads to and the commands that are refused.
`SharedKernel.Sandbox.Containers.Tests.Integration` runs commands in real rootless Podman containers and checks what they cannot reach. A
scripted stand-in covers an engine that fails. CI requires Podman, so there the tests fail instead of skipping.

`SharedKernel.ContentRights.Tests.Unit` verifies licence declarations, attribution validation and conversion of
reviewed image credits in process. The SEO and Blazor Site suites exercise their metadata and UI projections.

`SharedKernel.CommandLine.Tests.Unit` parses the shared `--root` option in process, and `SharedKernel.Forge.Tests.Unit` the
shared `--repository` and `--forge` options. Each
tool's own suite runs a command with `--root ""` to prove that the tool uses them.

`SharedKernel.CommandLine.Analyzers.Tests.Unit` compiles synthetic tools in process and checks that the thin-wrapper rules
report direct HTTP requests and types besides the entry point type, for top-level statements and an explicit `Main` alike.

`SharedKernel.Mediator.Benchmarks.Tests.Unit` tests the analyzer regression harness, not its timings. It checks that every
shipped diagnostic analyzer has one workload that compiles and makes it report, that the committed baseline holds exactly
the measured suites, and that the gate's statistics, verdicts, retry and baseline combination decide correctly.

`SharedKernel.VictoriaMetrics.Tests.Unit` checks the native instant query route, source timestamps, ambiguous signals and redacted transport failures.

`SharedKernel.PostgreSql.Tests.Unit` checks the unquoted PostgreSQL identifier rule in process: the accepted shape, the 63-byte
limit PostgreSQL would otherwise truncate at, and non-ASCII names.

`SharedKernel.Blazor.QuickGrid.Tests.Unit` renders a real `QuickGrid` with bUnit over the paged source: the prefetched first page, page numbers,
sort keys, the total, the re-render and the fixed failure copy.

`SharedKernel.Blazor.Site.Editing.Tests.Unit` renders the theme editor with bUnit in process: its controls, their binding, their
field paths and where a save's rule errors land.

`SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration` runs the Redis fixed-window store on a real Redis server: atomic counts
from two connections, window expiry, the outage translation, and the shared remote-IP policy in two in-process replicas whose keys
never hold a client address. The partition limiter, its fallback and its telemetry are tested in process in
`SharedKernel.AspNetCore.RateLimiting.Tests.Component`.

`SharedKernel.InfrastructureInventory.Tests.Unit` validates network addresses, host roles, hardware requirements and deterministic Ansible inventory rendering.
`SharedKernel.InfrastructureInventory.Sops.Tests.Component` checks encrypted files from a synthetic repository against its declared recipients.
`SharedKernel.InfrastructureInventory.Yaml.Tests.Unit` reads synthetic site documents through the versioned YAML schema.
`SharedKernel.Integrity.Tests.Unit` proves that framed hashing is unambiguous, that canonical JSON ignores member order and decimal scale, and that signing keys and key rings refuse invalid input and never print their material.
`SharedKernel.ImageIntake.Tests.Component` proves that the image intake scans the raw bytes before it sanitizes them, maps each refusal to one status, matches the declared type to the recognized format, enforces the decode limits, and reports stage durations and scanner failures through hooks.\n\n`SharedKernel.MalwareScanning.Tests.Unit` proves that the upload scan helper fails closed: a scanner failure, an unknown status and a null answer are unavailable, cancellation propagates, and a seekable stream is rewound.
`SharedKernel.Cryptography.Tests.Unit` proves the hand-written BLAKE2b, Argon2id and Bitwarden client key scheme without a server: the
RFC 7693 and RFC 9106 vectors, vectors generated by independent oracles, determinism and single-bit sensitivity, refusal of
hostile parameters, tamper rejection of every bit of an encrypted string, and wiping of key material. Large-memory vectors carry
the `Large` category so that mutation runs can leave them out while normal runs execute them.
It also proves the AES-256-GCM secret protector: a pinned payload, one refusal for every unreadable payload, key rotation and the
check at host start.

`SharedKernel.Custody.Tests.Component` proves the shared custody of the homelab tools with a synthetic store and fake sops and git: the credentials document, credential reads, the encrypted site store, the declaration root and the input failure filter.
`SharedKernel.Inventory.Tool.Tests.Component` exercises the inventory command against site files.
`SharedKernel.Installer.Tests.Unit` renders Debian and Ubuntu seed templates with synthetic commissioning identities and checks public NoCloud boot arguments.

`SharedKernel.Processes.OpenSsh.Tests.Component` verifies dedicated identity and host-pin handling, SFTP destinations and Linux argument boundaries.

`SharedKernel.ServiceRecovery.Tool.Tests.Component` exercises the recovery commands and site selection before a native operation.

`SharedKernel.UmamiRetention.Tests.Integration` runs the Umami retention job and its command against PostgreSQL databases with the schema of Umami 3.4.1. `umami-3.4.1.sql` is
Umami's own migration SQL in order, so each test gets an isolated database without starting Umami; replace it when the Umami pin moves to a version with new migrations.

## Shared test services

`SharedKernel.Npgsql.Tests`, `SharedKernel.ChangeSignals.Npgsql.Tests.Integration`,
`SharedKernel.EventSourcing.Npgsql.Tests.Integration`, `SharedKernel.EntityFrameworkCore.Tests` and `SharedKernel.UmamiRetention.Tests.Integration` need PostgreSQL;
`SharedKernel.Aspire.Hosting.Umami.Tests.Integration` needs Umami with a website; `SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration` needs
Redis. Their fixtures start nothing until a test needs the service, and then borrow it or start one of their own (see
`SharedKernel.Npgsql.Testing/README.md`, `SharedKernel.Aspire.Hosting.Umami.Testing/README.md` and `SharedKernel.Redis.Testing/README.md`). The assemblies stay separate and run in parallel.

- CI runs them together in the `services` slice (`dotnet ci run --slice services`). The tool starts the host
  `SharedKernel.TestServices.Host` once, waits for its ready file, runs the tests with the PostgreSQL server connection string in
  `SHAREDKERNEL_TESTING_POSTGRESQL_CONNECTION_STRING`, the Redis server connection string in
  `SHAREDKERNEL_TESTING_REDIS_CONNECTION_STRING` and the Umami website connection string in
  `SHAREDKERNEL_TESTING_UMAMI_CONNECTION_STRING`, and stops the host afterwards, so a complete run creates one PostgreSQL container,
  one Redis container and one Umami container, which keeps its data in a database on the PostgreSQL server.
- A plain `dotnet test --solution` or `dotnet test --project` starts no host. Each assembly that runs a test that needs a service
  starts one of its own on first demand, once for the assembly, so a complete run creates up to one PostgreSQL container per
  PostgreSQL assembly, one Redis container for the Redis assembly, and one Umami container with a PostgreSQL container of its own for
  the Umami assembly; a run that selects no such test creates none.
- To run assemblies against one instance of each service by hand, follow what the tool does: start `dotnet
  SharedKernel.TestServices.Host.dll` from the Release build with standard input from a pipe that you keep open and
  `SHAREDKERNEL_TESTING_SERVICES_READY_FILE` set to a new file path in a private directory; wait for that file, which holds one
  `NAME=value` line for each of the three variables; export each variable with the rest of its line as its value for the test run
  only; then close the pipe, or send SIGTERM, and wait for the host to exit, which removes the containers. A second signal ends the
  host at once, and so does a kill; Aspire's DCP process runs detached and then removes the containers within seconds, so that is the
  way out of a stop that hangs. While Aspire checks for a container runtime the host does not look at stop requests, which takes
  about a minute when there is none. The host prints no value it hands over and no password. It exits 1 without a ready file when the
  PostgreSQL or Redis server does not start; when Umami does not start, it writes why to standard error and hands over `Unavailable` for
  Umami, so only the Umami tests fail. The borrowed server must be one that Aspire started: `AspireTestApplicationTests` asserts that
  it listens on a port in DCP's range, so a PostgreSQL on port 5432 fails that test. Aspire hands the generated password to the
  container runtime as an `-e` argument, so other local users of a shared machine can read it in the process list for about a
  second while the container is created.

The `SharedKernel.SiteAppHost.Tests.Integration` suite borrows two pinned Syncthing peers from the shared service host. It checks refusal with the wrong identity, two-way transfers, and content and device identity after replacing both containers.

The `SharedKernel.ServiceRecovery.Tests.Integration` suite borrows two independent Compose projects from the shared service host. It checks encrypted capture, the durable source fence, restoration and independent readback with the normal recovery command.
