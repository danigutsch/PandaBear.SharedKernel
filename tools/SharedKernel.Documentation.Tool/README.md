# SharedKernel.Documentation.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

.NET tool that refreshes generated Markdown blocks, detects stale blocks, and checks documented facts
against source files.

## Prerequisites

The tool targets the repository's .NET version (`RepositoryTargetFramework`) and rolls forward to a later major runtime when that one is not installed. Run the tool from the repository root. The `--config` path, `docsPath`, and every `sourcePath`
and `documentPath` in the configuration resolve against the current directory; each block's `targetPath`
resolves against `docsPath`. `docsPath` must stay inside the current directory, and `check` accepts only
relative paths inside the current directory.

## Installation

Install a validated candidate as a local tool from the feed that holds it, such as the folder that
`dotnet ci stage-candidate` stages a candidate in. Add the feed to `NuGet.Config` and map
`PandaBear.SharedKernel.*` to it. Map every other package, for example `*`, to the existing source, because
a package without a mapping does not restore once source mapping is enabled. With the SDK pinned in
`global.json`, `dotnet tool install` rejects `--add-source` when package source mapping is enabled.

```text
dotnet tool install PandaBear.SharedKernel.Documentation.Tool --version <validated-candidate-version>
dotnet tool run docs -- verify --config <path>
```

In this repository, run the project without installing it:

```text
dotnet run --project tools/SharedKernel.Documentation.Tool -c Release -- verify --config docs/architecture/generated-diagrams.json
```

.NET tools run in full trust. Install only from trusted manifests and package sources.

## Usage

```text
dotnet docs generate --config <path>
dotnet docs verify --config <path>
dotnet docs check --config <path>
dotnet docs grafana check --dashboards <folder>
dotnet docs grafana verify --url <address>
```

| Command | Behavior |
| --- | --- |
| `generate` | Writes the generated Markdown blocks declared by a generator configuration and lists the changed files. |
| `verify` | Writes nothing. Lists stale files on standard error when any block differs from its generated content. Fails when a `project-clusters` block finds a project that belongs to no cluster or a project reference in a direction its clusters do not allow, and names both projects. |
| `check` | Writes nothing. Validates marked documentation facts against the sources a conformance configuration names. |
| `grafana check` | Writes nothing. Checks the static contract of the dashboard JSON files in each `--dashboards` folder (see `GrafanaDashboardContract`) and lists every violation on standard error. |
| `grafana verify` | Reads a running Grafana. Runs every panel query of the file-provisioned dashboards (or one `--dashboard` UID) through the datasource proxy and fails when a `data` panel returns no series or a query errors; `idle-ok` panels only need a valid query. Each `--dashboards` folder names checked-in files whose targets the provisioned dashboards must equal. `GRAFANA_USER` and `GRAFANA_PASSWORD` supply Basic credentials, sent only over https or to a loopback address. |

`--config` is required for `generate`, `verify` and `check`. `grafana check` and `grafana verify` accept `--dashboards` more than once, and `grafana verify` also accepts `--dashboard <uid>`. Add `--help` to any command to describe its options. A command line that starts with
`[diagram]` prints how it parses instead of running; an invalid command line exits 1.

## Limits and safety

- Every block declares one target Markdown file relative to the configured `docsPath`.
- Missing, duplicate, reversed, split, or misplaced generated markers fail before any file is written.
- Rooted targets, symbolic-link or junction paths, and generated marker text are rejected.
- `generate` replaces each changed file atomically.

The tool is a thin command line over `PandaBear.SharedKernel.Documentation`. Repository-specific system
maps, labels, source paths, and conformance checks belong in configuration.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | Documentation was refreshed or is current, or every conformance check passed. |
| 1 | `verify` found stale documentation, generation or a conformance check failed, or the command line is invalid. |
| 130, 143 | Ctrl+C or SIGTERM stopped the tool. |

Results go to standard output. Failures, stale-file lists, and command-line errors go to standard error.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Documentation.Tool`. C# namespace: `SharedKernel.Documentation.Tool`. Assembly/project identity: `SharedKernel.Documentation.Tool`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
