# Repo new command

Date: 2026-11-08. Status: accepted.

`dotnet repo baseline apply` keeps the baseline files of an existing repository, but a repository that does not exist yet has no
`.config/sharedkernel-repo.json` to apply. `dotnet repo new` starts one: it chooses a language and features, writes the matching files,
records them in a consumer configuration, and initializes Git. The
[repo tool README](../../tools/SharedKernel.RepoConfig.Tool/README.md#starting-a-repository) describes the options and features.

## Decision

`new` extends [the baseline tool](20261028-repo-baseline-tool.md) instead of adding a second content engine. It builds a baseline
configuration in memory from the chosen language and features, plans it with the baseline planner, writes it with the baseline writer in
one rollback batch, and writes the same baseline section to `.config/sharedkernel-repo.json`. After `new`, `baseline verify` and
`baseline apply` work on the repository without further setup. Files that the owner is meant to edit, or that have no comment syntax for
the marker (`AGENTS.md`, `global.json`, `NuGet.Config`, `Directory.Build.props`, and policy files from caller sources), are written once instead of managed, and
`dotnet repo seed-drift` compares them with the current catalog on request. The catalog embeds neutral content only; owners, copyright
holders, forges, images and pinned actions come from the caller.

Files for one subject, such as work by coding agents, come from a pack: a directory of templates with a `repo-pack.json`, which the
owner of that subject keeps. The tool knows the format and nothing about the subject.

## Rejected alternative

`dotnet new` templates. A template writes files once and records neither the managed-file marker nor a baseline configuration, so the new
repository could not be verified or brought up to date with `baseline`, and its content would live in a second source beside the
embedded profiles.

## Cost

- Every new feature grows the tool's catalog and options, and its content ships with tool releases. A pack does neither, but its files are
  written once and `baseline apply` does not update them.
- A failure of `git init` or of a Git setting after the file batch leaves the files in place; remove the directory and rerun, or run
  `git init` and `baseline apply` in it.

## Deferred

- Further forge-specific administration, in the deferred `forge` group.
- Further languages.
