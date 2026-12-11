# Package advisories and release dates

Date: 2026-11-09. Status: accepted.

`UpdatePolicy` judges an update from advisories and a release time, and an empty advisory list means "no known advisories". Nothing
supplied those inputs, and a caller whose feed failed could pass an empty list and get `Allow`. This decision adds the sources and makes a
failed lookup impossible to mistake for an empty one. The [engine README](../../src/SharedKernel/SharedKernel.Packages/README.md)
describes the sources, their limits, and the policy.

## Decision

- **A failed lookup is a failure.** `IAdvisorySource`, `IReleaseDateSource` and `ILatestVersionSource` return `Result`. A failed,
  refused, oversized, unreadable or partial lookup is a failure, never an empty success, and `UpdatePlanner` returns no decisions at all
  when any source fails. A package the registry does not know is reported as not checked, and the tool exits 2 whenever anything was not
  checked.
- **Network access is opt-in per call.** Every port method takes a `NetworkAccess`, `Denied` by default; without `Allowed` the adapters
  answer `Forbidden` without a request. The tool's `updates` command sets it only from `--allow-network`.
- **OSV for advisories, crates.io and npm for release dates.** `OsvAdvisorySource` and `RegistryReleaseSource` read them over an
  injected `HttpClient`. An advisory whose severity cannot be read counts as `High`.
- **apt is not checked by the tool.** OSV names Debian and Ubuntu packages by source package, so an installed binary package with
  another name (`libc6`, source `glibc`) matches nothing and would look clean.
- **The cache is in memory.** Answers are kept per source object for an hour; an error is never cached.

## Rejected alternative

A file cache. The tool is a one-shot process, so a file would add a writable trust surface and stale advisories for no gain; a long-lived
caller gets the in-memory cache.

## Cost

- Every `updates` run with `--allow-network` queries OSV and the registries again.
- Only cargo and npm are checked; other managers are reported as unsupported.
- The record weighs no other advisory source, such as the GitHub Advisory Database or deps.dev.

## Deferred

- Snap, Homebrew and apt release dates.
- A persistent cache.
- Version-aware evaluation of non-SemVer or unsupported OSV ranges.
- Spacing of crates.io requests (its crawler policy asks for one a second); the tool looks up a few crates sequentially.
