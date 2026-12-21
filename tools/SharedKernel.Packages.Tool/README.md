# PandaBear.SharedKernel.Packages.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Compares the packages that a repository declares in `.config/sharedkernel-packages.json`, per package manager, with the
packages that are installed. Only `apply --execute` installs; every other command reads and reports, and nothing removes
packages. It refuses a declaration in
which one package has more than one owner, because two package managers would then fight over it.

## Prerequisites

The tools of the declared managers on `PATH`: `dpkg-query` for `apt`, `cargo`, `npm`, `flatpak`, `snap`, and `brew`. Executables resolve
only from the absolute directories of `PATH`. A manager with no declared package needs no tool.

## Installation

Install a validated candidate as a local tool from a trusted feed. Add the feed to `NuGet.Config`, map
`PandaBear.SharedKernel.*` to it, and map every other package, for example `*`, to the existing source.

```text
dotnet tool install PandaBear.SharedKernel.Packages.Tool --version <validated-candidate-version>
```

A local tool runs as `dotnet tool run syspackages -- plan`.

## Usage

```text
dotnet syspackages plan
dotnet syspackages plan --root ../machine-config
dotnet syspackages --help
```

`updates` judges each declared, installed, unpinned cargo and npm package against its registry's newest stable version,
advisories from [osv.dev](https://osv.dev), and a minimum release age. Network lookups require `--allow-network`:

```text
dotnet syspackages updates --allow-network
dotnet syspackages updates --allow-network --minimum-release-age-days 14
dotnet syspackages updates --allow-network --root ../machine-config
```

It sends the package names and versions to `api.osv.dev`, `crates.io` and `registry.npmjs.org` over HTTPS. Without
`--allow-network` it refuses, says so, and contacts nothing. Each line is `manager: Decision name installed -> newest:
reason`. `Allow` requires a known upgrade meeting the release age. `Hold` explains an unproven upgrade or an age
delay. `Urgent` names a documented fix for the installed version's affected interval. `Block` names a candidate advisory.
If any lookup fails, no decision is printed for that manager and the
exit code is 2. A package that its registry does not know (a git or path crate, a linked npm package) is reported as "not on the registry; not checked", the other packages are still judged, and the exit code is 2. apt, Flatpak and other managers have no release-date source and are reported as unsupported and skipped, also with exit code 2, so exit 0 always means a complete result.
The age comes from `--minimum-release-age-days` or, without it, `minimumReleaseAgeDays` in the configuration; one of the
two is required.

```text
cargo: Allow bat 0.24.0 -> 0.26.1: The candidate has been public for 30 days; the minimum is 7 days.
cargo: Hold fd-find 9.0.0 -> 10.0.0: The candidate is too new; it can be installed in 5 days.
```

`review` opens a terminal view. Select a manager with the arrow keys, press Tab to focus and scroll its
details, and press Esc to close. The view shows the declaration and installed differences. With `--allow-network` it also
shows update decisions, release-age reasons, and packages the policy could not check. The same setting or
`--minimum-release-age-days` override as `updates` is required for those checks.

```text
dotnet syspackages review
dotnet syspackages review --allow-network --minimum-release-age-days 14
```

If input or output is redirected, `review` uses the existing `plan` output and exit code. With `--allow-network`
it uses the `updates` output and exit code. On a terminal, exit code 1 means the installed state differs from the
declaration, and exit code 2 means an observation or update check was incomplete.

Press F2 to edit the selected manager's comma-separated set of `name` or `name=version` entries.
Ctrl+S validates the whole declaration and asks before saving. The default is Cancel.
Esc leaves the editor. A confirmed save replaces that manager's set in the repository file and closes review.
The file must still match the snapshot opened by review. Installed state and evaluated update decisions describe
the original declaration. Saving installs nothing; run `apply` for that.

`plan` takes `--root <path>`, the repository root, which defaults to the current directory. A relative root resolves from
the current directory, an empty value is a command-line error, and a root that is not an existing directory fails with `--root is not an existing directory: <path>`. It prints one line for each
declared package that is not met, then a summary. When a manager cannot be read, the other managers are still reported, the
error is printed, and there is no summary:

```text
apt: install libreoffice
cargo: change ripgrep from 13.0.0 to 14.1.0
2 of 14 declared packages need a change.
```

## Applying

`apply` lists each missing or differing package with the privilege its installation needs, and installs nothing:

```text
dotnet syspackages apply
dotnet syspackages apply --execute
dotnet syspackages apply --execute --allow-elevation
```

```text
apt: install git (elevated)
cargo: install ripgrep=14.1.0 (unprivileged)
Preview only. Pass --execute to install.
```

`--execute` installs the unprivileged changes. apt, snap and Flatpak changes also need `--allow-elevation`; they run
through `/usr/bin/sudo` with fixed program paths, and `sudo` asks for a password on the terminal when it needs one. A failed
or refused change does not stop the later ones. The installed packages are then read again, so exit code 0 means the
declaration is met.

| Manager | Installed with | Supported declaration |
| --- | --- | --- |
| `apt` | `apt-get --no-remove` | A name, after `apt-cache` shows a package with exactly that name. `name=version` refreshes the apt sources and installs without recommended packages. |
| `snap` | `snap install` | A name. |
| `flatpak` | `flatpak install --system` from the configured remote | An application ID. |
| `cargo` | `cargo-binstall`, never compiling | `name=version` with a full `major.minor.patch` version. |
| `npm` | `npm install --global` | `name=version` with a full `major.minor.patch` version. |
| `brew` | Not supported | |

Everything else is listed as `unsupported`. The programs start in the home directory, so configuration files in the
repository do not change what is installed. The tool adds no package sources or Flatpak remotes and installs no package
manager.

## Configuration

`.config/sharedkernel-packages.json` is strict JSON with `"version": 1`:

```json
{
  "version": 1,
  "packages": {
    "apt": ["git", "libreoffice"],
    "cargo": ["ripgrep=14.1.0", "bat"],
    "npm": ["corepack"],
    "flatpak": ["org.telegram.desktop"],
    "snap": ["firefox"],
    "brew": ["ripgrep"]
  },
  "minimumReleaseAgeDays": 7,
  "installation": {
    "npm": "mise",
    "flatpakRemote": "flathub",
    "aptWithoutRecommends": ["podman-docker"]
  }
}
```

- The managers are `apt`, `cargo`, `npm`, `flatpak`, `snap`, and `brew`. Each entry is a package name, or `name=version` to require
  exactly that version.
- `installation` and each of its settings are optional. `npm` is `npm` (the default, found on `PATH`) or `mise`, which
  makes every command read and install global packages with the npm that mise selects in the home directory, through
  `mise exec`, without installing tools. `flatpakRemote` names a system remote that is already configured; the default is
  `flathub`. `aptWithoutRecommends` lists apt packages installed without their recommended packages.
- `minimumReleaseAgeDays` is optional, a whole number from 0 to 3650, and read by `updates` only.
- **One owner per package.** A name that appears under two managers, or twice under one, is an error that names the
  package and the managers, and nothing is run. The owner is the name: a pin does not make two declarations different.
- `flatpak` covers the system installation only: an application installed for a user is reported as missing.
- Versions are compared as text, exactly. apt names include an architecture, such as `libc6:amd64`, when a bare name is
  ambiguous. A Homebrew formula with more than one installed version is an error until `brew cleanup` removes the old
  ones; brew prints nothing when it has nothing installed, which reads as an empty list.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | Every declared package is installed. |
| 1 | A declared package is missing or at another version. Nothing else is wrong. |
| 2 | The result cannot be known: a package has more than one owner, the configuration is invalid or missing, a tool is not on `PATH`, `--root` is not an existing directory, or a tool failed, ran too long, wrote too much, or printed something unreadable. |

For `apply` without `--execute` the codes are those of `plan`. With `--execute`, 0 means the second read found every
declared package, and 2 means a change failed, was refused or is unsupported, or a package is still missing.

For `updates`, 0 means every declared, installed, unpinned package was checked and the decisions were printed, and 2 means the result
is unknown or incomplete: the network was not allowed, the age is missing or invalid, a tool is missing or unreadable, any
lookup failed, or a package or manager could not be checked. A `Block`
or `Hold` decision is information, not a failure.

## Limits

- `updates` cannot order versions, so a newest stable version that differs from the installed one is listed even when it is
  older.
- OSV answers for the exact versions that are asked about; an advisory that OSV does not know of is not found.

- A tool that leaves a background process holding its output open after it exits is an error; that background process is
  not stopped.
- `plan` reads the installed state and nothing else. A package that is installed by a second manager and not declared
  for it is not reported.
