# PandaBear.SharedKernel.Packages.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Compares the packages that a repository declares in `.config/sharedkernel-packages.json`, per package manager, with the
packages that are installed, and installs the pinned release assets that `.config/sharedkernel-externals.json` declares. Only
`apply --execute` and `externals --execute` install; every other command reads and reports, and nothing removes
packages. It refuses a declaration in
which one package has more than one owner, because two package managers would then fight over it.

## Prerequisites

The tools of the declared managers on `PATH`: `dpkg-query` for `apt`, `cargo`, `npm`, `flatpak`, `snap`, and `brew`. Executables resolve
only from the absolute directories of `PATH`. A manager with no declared package needs no tool. `externals --execute` needs `xz`
for a `tar.xz` archive and `bzip2` for a `tar.bz2` archive or a `bz2` executable, and no other program.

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

## External assets

`externals` lists each release asset declared in `.config/sharedkernel-externals.json` that is not installed as pinned. It reads
only local files, and downloads and installs nothing without `--execute`:

```text
dotnet syspackages externals
dotnet syspackages externals --root ../machine-config --home ../test-home
dotnet syspackages externals --execute
```

```text
archive: install .local/share/tool
executable: install .local/bin/tool
Preview only. Pass --execute to install.
```

An entry is listed as `install` when nothing exists at its target, and as `replace` when something does, whether or not it is an
earlier installation of that asset.

`--home` is the existing directory that the targets are relative to; it defaults to the user profile directory, and a relative
value resolves from the current directory. When the user profile directory is unknown, the command fails with exit code 2 until
`--home` is given. `--root` works as for `plan`.

`--execute` installs the listed entries one after another and prints the outcome of each. A failed entry keeps its previous
installation and does not stop the later ones. The installed state is then read again, so exit code 0 means that every entry for
this platform is installed as pinned.

- A download uses HTTPS, follows at most five redirects, and is refused above 256 MiB, after ten minutes, or when its SHA-256
  differs from the pin. Nothing reads the content before that check.
- An archive is extracted beside its target into a directory whose name starts with `.`, and replaces the target only when
  the digest of the extracted tree equals `treeSha256`. A failure deletes that directory. An archive expands to at most 1 GiB and
  65536 entries; an entry that would leave the tree, a hard link, and a symbolic link that leaves the tree are refused.
- Replacing an archive replaces the whole directory, including files that a tool wrote into it and those listed in
  `ignoredFiles`. The previous tree is never deleted: it is kept beside the target as `<target>.previous-<id>`, the outcome prints
  its path, and you delete it when you no longer need it. If the run ends between the two renames, the target is missing and the
  next run installs it again.
- An executable has at most 256 MiB, replaces its target in one step, and gets the mode `rwxr-xr-x`. The previous file is not
  kept.
- `xz` and `bzip2` are external programs found on `PATH`, because .NET has no decoder for these formats. They run without a shell,
  in a private temporary directory, without forge tokens or their option variables such as `XZ_OPT`, and only on content that
  passed its pin. A run is stopped after ten minutes or above 1 GiB of output, 256 MiB for an executable. A missing program is no problem for the preview.
  With `--execute` it fails its entries before anything is downloaded; an archive without a `format` shows only after the
  download that it needs one.
- A target that is a file where an archive needs a directory, a directory where an executable needs a file, behind a symbolic
  link, or unreadable is reported as an error and is never replaced.
- An interrupted run can leave a directory `.<name>.staging-<id>` beside the target and a directory
  `sharedkernel-externals-<id>` under the system temporary directory; both are safe to delete.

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

### External asset configuration

`.config/sharedkernel-externals.json` is strict JSON with `"version": 1`. `archives` and `executables` are optional:

```json
{
  "version": 1,
  "archives": [
    {
      "target": ".local/share/tool",
      "url": "https://example.com/releases/tool-1.0.tar.gz",
      "sha256": "0000000000000000000000000000000000000000000000000000000000000000",
      "treeSha256": "0000000000000000000000000000000000000000000000000000000000000000",
      "stripComponents": 1,
      "ignoredFiles": ["log.txt"]
    }
  ],
  "executables": [
    {
      "target": ".local/bin/tool",
      "url": "https://example.com/releases/tool-1.0-linux-x64.zip",
      "sha256": "0000000000000000000000000000000000000000000000000000000000000000",
      "installedSha256": "0000000000000000000000000000000000000000000000000000000000000000",
      "format": "zip",
      "member": "tool-1.0/tool",
      "platform": "linux-x64"
    }
  ]
}
```

| Property | Of | Meaning |
| --- | --- | --- |
| `target` | Both | The installed path, relative to the home directory, with `/` separators. Entries that can be installed on the same platform, because their `platform` is equal or absent, have different targets, and none is inside another. |
| `url` | Both | An absolute `https` address without user information. |
| `sha256` | Both | The SHA-256 of the downloaded file, 64 hexadecimal digits. |
| `platform` | Both | Optional: `linux-x64`, `linux-arm64`, `osx-x64`, `osx-arm64`, `win-x64`, or `win-arm64`. On another platform the entry is skipped and not reported. |
| `treeSha256` | Archive | The [tree digest](../../src/SharedKernel/SharedKernel.IO/README.md#pinned-downloads-and-verified-installation) of the installed directory. When it differs, the error names the digest of the extracted tree. |
| `stripComponents` | Archive | Optional: how many leading path segments are removed from every entry, 0 (the default) to 2. |
| `format` | Archive | Optional: `tar`, `tar.gz`, `tar.xz`, or `tar.bz2`. Without it the first bytes of the content decide. |
| `localSource` | Archive | Optional: a file, relative to the repository root, that is used instead of a download and is checked against `sha256` too. |
| `ignoredFiles` | Archive | Optional: files, relative to the target, that the tool writes itself. A regular file there is not part of the digest; a link or a directory there is. |
| `installedSha256` | Executable | The SHA-256 of the installed file. |
| `format` | Executable | `raw`, `bz2`, `tar.gz`, or `zip`. |
| `member` | Executable | The exact name of the archive entry to install, as the archive stores it, such as `./tool`. Required for `tar.gz` and `zip`, forbidden for `raw` and `bz2`. |

Control characters are not allowed in `target`, `url`, `localSource`, `ignoredFiles`, or `member`. An invalid entry fails the command before anything is changed, with a message that names its target.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | Every declared package is installed. |
| 1 | A declared package is missing or at another version. Nothing else is wrong. |
| 2 | The result cannot be known: a package has more than one owner, the configuration is invalid or missing, a tool is not on `PATH`, `--root` is not an existing directory, or a tool failed, ran too long, wrote too much, or printed something unreadable. |

For `apply` without `--execute` the codes are those of `plan`. With `--execute`, 0 means the second read found every
declared package, and 2 means a change failed, was refused or is unsupported, or a package is still missing.

For `externals` without `--execute`, 0 means every external asset for this platform is installed as pinned, 1 means one would be
installed, and 2 means the configuration is invalid or missing, `--root` or `--home` is not an existing directory, the user
profile directory is unknown and `--home` is absent, or a target
cannot be read or cannot take its entry. With `--execute`, 0 means the second read found every asset installed, and 2 means
anything else.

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
