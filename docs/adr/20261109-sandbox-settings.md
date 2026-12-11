# Sandbox settings

Date: 2026-11-09. Status: accepted.

A coding agent's sandbox is configured in its settings file, and a config manager once overwrote `sandbox.filesystem.allowWrite`
wholesale, dropping entries that people had added by hand. `dotnet sandbox settings plan|apply|verify` generates the `sandbox` section
from a profile plus the consumer's `.config/sharedkernel-sandbox.json` and merges it into the existing file. The
[sandbox tool README](../../tools/SharedKernel.Sandbox.Tool/README.md#settings) describes the configuration, the profile, and the risk
flags; the [Claude Code package README](../../src/SharedKernel/SharedKernel.Sandbox.ClaudeCode/README.md) describes the file format and
the atomic write.

## Decision

- **Additive merge with no ownership record.** The tool appends the entries it is asked for and leaves everything else, including unknown
  keys and hand-added entries. `verify` checks that the configured entries are present, and that the `removeDenyRead` entries are absent.
- **One explicit removal.** `removeDenyRead` removes exactly the listed entries, needs a flag that states the risk, and cannot name a path
  that `deniedReadPaths` or `denyRead` requires.
- **Risk flags gate only writing.** A request that widens the sandbox (all Unix sockets, excluded commands, removing a denied read,
  broad or sensitive write access) makes `apply --force` exit 2 unless the flag that names the risk is passed. `plan`, `verify`, and a
  preview change nothing, so they report as if the flag were passed and print a warning.

## Rejected alternative

A sidecar list of the entries the tool manages, which would allow removing stale ones. The list can go stale or be edited, and a wrong
removal is exactly the bug this tool fixes; a marker key cannot live in the settings file itself.

## Cost

- An entry dropped from the configuration stays in the settings file until a person removes it.

## Deferred

- Other agents' settings formats, and profiles for other ecosystems.
- Removing stale managed entries, which needs a safe ownership record.
- Managing `enabled`, `allowRead`, and `allowUnixSockets`.
