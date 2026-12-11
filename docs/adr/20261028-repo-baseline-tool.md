# Repo baseline tool

Date: 2026-10-28. Status: accepted.

Repositories on GitHub and on self-hosted forges need the same baseline files: `.gitattributes`, `.editorconfig`, `.gitignore`, a README
skeleton, `CODEOWNERS`, issue and pull request templates, and CI workflow wrappers. `dotnet repo baseline verify` reports drift from the
configured baseline and `baseline apply` previews or writes it. The consuming repository supplies every policy value through
`.config/sharedkernel-repo.json`; the [repo tool README](../../tools/SharedKernel.RepoConfig.Tool/README.md#repository-baseline) describes
the format, the profiles, the statuses and the Git settings.

## Decision

- **Embedded neutral profiles plus consumer sources.** The tool embeds neutral content for files that carry no policy. A configuration
  entry names the target path and either a profile or a `source` file in the consumer repository. Policy-bearing files (`CODEOWNERS`
  owners, CI workflow wrappers) always use a `source`, so no owner, runner label, host name, or registry reaches the tool, and no profile
  names a forge.
- **An in-file marker instead of a state file.** Every written file starts with one comment line that holds the SHA-256 of the rest. The
  marker shows that a file is managed, that nobody edited it by hand, and, compared with the desired content, that it is current.
- **Git settings from an allowlist.** Repository-local settings are written with `git config --local`, never by editing `.git/config`,
  and only allowlisted keys are accepted, so a configuration cannot set a key that runs code or redirects authentication. Hooks are
  versioned in a tracked directory that `core.hooksPath` names.

## Rejected alternatives

- Fetching content from a shared template repository: every run would need the network and a trust decision.
- Profiles that only the consumer supplies: every repository would copy the same neutral files.
- A state file that lists the managed files: it can go stale or be edited apart from the files it describes.

## Cost

- Changing neutral content needs a release of the tool.
- JSON files cannot be managed, because JSON has no comments for the marker.
- A conflict anywhere (an unmanaged or hand-edited file, a different Git setting) makes `apply` write nothing until the consumer resolves
  it or sets `overwriteExisting`.

## Deferred

- A `forge` command group with GitHub and Forgejo REST clients (repository settings, labels, branch protection), reusing the
  `github sync-labels` preview and `--force` pattern.
