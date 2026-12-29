# PandaBear.SharedKernel.Packages.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Compares the packages that a repository declares in `.config/sharedkernel-packages.json`, per package manager, with the
packages that are installed, prepares the package sources and managers that they need, and installs the pinned release assets that `.config/sharedkernel-externals.json` declares. Only
`apply --execute` and `externals --execute` install; every other command reads and reports, and nothing removes
packages. It refuses a declaration in
which one package has more than one owner, because two package managers would then fight over it.

## Prerequisites

The tools of the declared managers on `PATH`: `dpkg-query` for `apt`, `cargo`, `npm`, `flatpak`, `snap`, and `winget`. Executables resolve
only from the absolute directories of `PATH` and from the declared `searchPaths` before them, with two exceptions: `dpkg-query`, `flatpak`,
and `snap` always run from `/usr/bin`, and `brew` comes only from its declared prefix. PowerShell modules need `pwsh` 7.4 or later; with a `brew` section it is also
looked up in `<prefix>/bin`. A manager with no declared package needs no tool. A
missing tool is reported, and the other managers are still planned. The setup steps read the host with `/usr/bin/stat`, `sha256sum`, `cat`,
`dpkg-query`, `flatpak` and `snap`, and need Linux; those of Homebrew, PowerShell modules, and [setup commands](#setup-commands) also run on macOS, WinGet needs Windows, and [Nix](#nix) needs Linux x64 with systemd. `externals --execute` needs `xz`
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
dotnet syspackages updates --allow-network --include-pinned
dotnet syspackages updates --allow-network --manager cargo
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

A package that is pinned with `name=version` is listed as not checked. With `--include-pinned` it is judged by the same rules from its
pinned version, whether it is installed or not, and the line shows the pin. The declaration is not edited:

```text
cargo: Allow bat 0.24.0 -> 0.26.1 (pinned to 0.24.0): The candidate has been public for 30 days; the minimum is 7 days.
```

`--manager <manager>` limits the check to one package manager. The others are not read, listed, or part of the exit code.

`review` opens a terminal view. Select a manager with the arrow keys, press Tab to focus and scroll its
details, and press Esc to close. The view shows the declaration and installed differences. With `--allow-network` it also
shows update decisions, release-age reasons, and packages the policy could not check. The same setting or
`--minimum-release-age-days` override as `updates` is required for those checks.

```text
dotnet syspackages review
dotnet syspackages review --allow-network --minimum-release-age-days 14
dotnet syspackages review --manager cargo
```

`--manager <manager>` limits the review to one package manager. Only that manager, and the setup phases that prepare or use it, are read,
listed, and part of the exit code.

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
pending setup step and each declared package that is not met, then a summary. When a phase or a manager cannot be read, or the
tool of a manager is missing, the others are still reported, the error is printed, and there is no summary:

```text
apt: install libreoffice
cargo: change ripgrep from 13.0.0 to 14.1.0
2 of 14 declared packages need a change.
```

## Applying

`apply` lists each pending setup step and each missing or differing package with the privilege it needs, and changes nothing:

```text
dotnet syspackages apply
dotnet syspackages apply --execute
dotnet syspackages apply --execute --allow-elevation
```

```text
sources: configure the apt repository vendor (elevated)
sources: refresh the apt package index (elevated)
prerequisites: install the apt package snapd (elevated)
remotes: add the Flatpak remote flathub from https://dl.flathub.org/repo/flathub.flatpakrepo (elevated)
apt: install git (elevated)
connections: connect tool:hardware-observe (elevated)
nix: install Nix 2.30.0 in multi-user daemon mode and enable nix-command, flakes (elevated)
tools: select node@24 with mise (unprivileged)
homebrew: turn off the Homebrew analytics (unprivileged)
cargo: install ripgrep=14.1.0 (unprivileged)
brew: install wget (unprivileged)
modules: install the PowerShell module Pester 5.7.1 or later from PSGallery (unprivileged)
brew: jq is installed and not declared; it is not changed.
Preview only. Pass --execute to install.
```

`--execute` applies the unprivileged steps and changes. Elevated ones also need `--allow-elevation`; they run
through `/usr/bin/sudo` with fixed program paths, and `sudo` asks for a password on the terminal when it needs one. A failed
or refused step or change does not stop the later ones, with two exceptions: apt, Flatpak, and Homebrew packages are not attempted while the
declared sources of that manager are not in place, or Homebrew is not as declared, and nothing of the account is started when `sudo` keeps its
cached credentials. An installed list that cannot be read stops the package changes on its side of the `elevation` phase. Everything is then read again, so exit code 0 means the declaration is met.

### Who may change the repository

The settings decide what runs through `sudo`. `plan`, `apply`, `updates`, and `review` therefore refuse them on Linux and macOS, with exit
code 2 and before any program starts, unless all of this is true:

- `.config/sharedkernel-packages.json`, `.config`, and the root belong to your account or root, are not writable by the group or others, and
  are not links. Only the path that `--root` names may lead through links.
- Every directory above the root, up to `/`, belongs to your account or root and is not writable by the group or others. A sticky one, such
  as `/tmp`, is accepted when the root belongs to your account.

`plan`, `apply`, and a `review` that prints a plan have the same rule for every `keyFile` and for a Nix archive in `archiveDirectory`, with the
directories that lead to them. A missing key file is an error of its phase, and a missing archive is downloaded.

A checkout made with a umask of 002 is accepted when its group holds only your account, as on Ubuntu, and no access list gives another account a right. A group with other members is refused. In a user namespace where `/` belongs to `nobody`, every checkout is refused.

Two more checkouts are refused because of where they are:

- One that belongs to another account than the one that runs the tool, also when that is root. A container job that runs as root on a mounted
  checkout of another account is such a case. Run the tool as the owner, let the job make its own checkout, or give the checkout to the
  account that runs the tool.
- One on a mount that shows every file as writable by all, such as a Windows drive inside WSL. `chmod` has no effect there. Copy or clone the
  repository to a file system with real owners and modes, such as the home directory in the distribution.

The links in the path that `--root` names are resolved once, so every read of a run sees the same repository.

- On Linux the directories stay open while the files are read. On macOS they are checked by path, so an exchange of a directory between
  the check and the opening of the file is not excluded. The file itself is checked again after it is opened.
- The rule reads owners and permissions. It does not read access control lists, which can give another account more rights.
- On Windows only links are refused, because no command there uses `sudo`; WinGet runs as your account.
- `externals` does not have this rule. It reads its own file and never uses `sudo`.
- No test runs the check of macOS on macOS. Its code by path runs in the tests on Linux.

### Order of the phases

The phases run in this order. Each one is read when it begins, so a manager that an earlier phase installed is used by a later one.
Everything elevated, which includes [Nix](#nix), runs first. The later installers run downloaded code as the account, so `sudo` forgets its
cached credentials before the first of them starts.
Ctrl+C and SIGTERM stop the running program, and `sudo -k` still runs. When that fails, the command
prints an error with exit code 2; run `sudo -k` yourself. The command has 20 seconds to stop. After that the process ends with exit code 130
for Ctrl+C or 143 for SIGTERM, and `sudo -k` may not have run, so run it yourself then too.

| Phase | Declared in | What a step does | Privilege |
| --- | --- | --- | --- |
| `sources` | `sources.apt` | Installs the signing key as `/etc/apt/keyrings/<name>.asc` or `.gpg` and the repository as `/etc/apt/sources.list.d/<name>.list`, both `root:root` with mode `0644`, when content, owner, or mode differ. Then refreshes the package index, also when apt has no index of a declared repository. | Elevated |
| `prerequisites` | `prerequisites.apt` | Installs a missing apt package with `apt-get --no-remove`. | Elevated |
| `remotes` | `sources.flatpak` | Adds a system remote that does not exist, and reads it back. An address other than the declared one, or no signature verification, fails the step. | Elevated |
| Packages of root | `packages` | Installs the `apt`, `flatpak`, and `snap` packages. | Elevated |
| `connections` | `snapConnections` | Connects a snap plug that is not connected. | Elevated |
| `nix` | `nix` | Installs Nix in daemon mode, or enables its daemon socket or its experimental features. | Elevated |
| `elevation` | Always | Runs `sudo -k` when an elevated program ran. It is listed only when it fails, and then no later phase is started or read. | Unprivileged |
| `tools` | `mise.tools` | Runs `mise use --global <name>@<version>` when no installed, active version matches. Node downloads are verified. | Unprivileged |
| `beforePackages` | `setup.commands` | Runs a [setup command](#setup-commands) whose condition does not hold, such as the installer of a language toolchain. | Unprivileged |
| `homebrew` | `brew` | Runs `brew analytics off` when `disableAnalytics` is set and the analytics are on, and reads the state again. A forbidden or contradicting package is an error instead, and then nothing of Homebrew is changed. | Unprivileged |
| Packages of the account | `packages` | Installs the `cargo`, `npm`, `brew`, and `winget` packages. | Unprivileged |
| `modules` | `powershellModules` | Installs a module for the account when no installed version is at least the minimum. | Unprivileged |
| `afterPackages` | `setup.commands` | Runs a setup command that needs the installed packages, such as one that creates a virtual machine. | Unprivileged |

- A signing key is a file of the repository. One that is larger than 64 KiB or differs from `keySha256` is refused, and then nothing of its
  repository is written. One behind a symbolic link, or that [another account can change](#who-may-change-the-repository), stops the command.
- A line `configure the apt repository <name> and replace <path>` means that a file with other content, perhaps of another owner, exists at
  that path and is overwritten.
- Root copies every file that it installs into a private directory of its own, and checks there that the copy is a regular file with the
  verified content, so another program of the same account cannot exchange the file after the check.
- Every elevated program gets a fixed environment and nothing from the caller:
  `/usr/bin/sudo -- /usr/bin/env -i PATH=/usr/sbin:/usr/bin:/sbin:/bin LC_ALL=C DEBIAN_FRONTEND=noninteractive <program> <arguments>`. A
  proxy that apt needs belongs in the apt configuration.
- The forge tokens of the caller, such as `GITHUB_TOKEN`, reach no program that the setup starts.
- A Flatpak remote that exists with another address, without signature verification, or disabled, is an error. It is never changed.
- Without `sha256`, only HTTPS protects the `.flatpakrepo` file, which holds the signing key of the remote. With it, the file is downloaded,
  refused above 1 MiB or when its SHA-256 differs, and `flatpak` reads a copy that root verified.
- Sources, prerequisites, remotes, and connections that are no longer declared stay on the host.
- Homebrew formulae installed on request and casks that are not declared are listed as information. They are never removed and do not
  change the exit code.
- With `brew.reportOutdated`, `plan` and `apply` list the packages that `brew outdated --quiet` prints, as information. Nothing is upgraded, and
  the exit code does not change, also when the list cannot be read: one line then says why. The tool keeps `brew` from updating itself, so the
  list is as new as the last `brew update`. With a `serviceOwner` that is another account, `sudo` drops the variable that prevents the update. The list is
  then read only after `apply --execute`, and `plan` says so.
- A PowerShell module is installed with `Install-PSResource -Scope CurrentUser -TrustRepository`. The script is fixed text, and the name,
  the version range, and the repository are separate arguments.
- With a `brew` section, `pwsh` is searched in `installation.searchPaths`, then in `<prefix>/bin`, then on `PATH`, so a `pwsh` that Homebrew
  installs is found. A prefix that Homebrew is not used from, such as that of another account, is not searched. Besides `pwsh`,
  only `brew` itself comes from there, and never a program that runs elevated.

| Manager | Installed with | Supported declaration |
| --- | --- | --- |
| `apt` | `apt-get --no-remove` | A name, after `apt-cache` shows a package with exactly that name. `name=version` refreshes the apt sources and installs without recommended packages, or installs the file that `downloads.apt` declares for it. |
| `snap` | `snap install` | A name. |
| `flatpak` | `flatpak install --system` from the configured remote | An application ID. |
| `cargo` | `cargo-binstall`, never compiling | `name=version` with a full `major.minor.patch` version. |
| `npm` | `npm install --global` | `name=version` with a full `major.minor.patch` version. |
| `brew` | `brew install --formula`, or `--cask` for a name in `brew.casks` | A name without a tap. |
| `winget` | `winget install --exact` from the community source, silent, accepting the source and package agreements | A package identifier. |

apt, snap, and Flatpak changes are elevated; the others are unprivileged and never run through `sudo`, except Homebrew with a `serviceOwner`. Two managers refuse elevation:

- **Homebrew** never runs as root. Without `serviceOwner`, `brew`, its prefix, and the home directory must belong to the current account; otherwise it is an error, and
  `brew` is not started. `brew` reads settings from the home directory. No `HOMEBREW_*` variable of the caller reaches `brew`, so a mirror
  or another `git` or `curl` set there has no effect. The tool sets only those that turn off the update of Homebrew and of other packages,
  the cleanup, and, unless `allowSudo` is set, `sudo`. The `brew.env` files that `brew` reads itself still apply. With `allowSudo`, `brew`
  can ask for the password again. `sudo -k` then runs after the Homebrew phase, before another program of the account starts after `brew`
  changed something, and after the packages. When it fails, no later program of the account is started. It does not run when `/usr/bin/sudo`
  cannot elevate.
    - With `serviceOwner`, that account must own the prefix and `brew`, and the tool never starts `brew` as the current account, unless both are the same.
      Every command is `/usr/bin/sudo -k -n -H -u <account> -- <prefix>/bin/brew <arguments>` from the directory `/` with only `PATH` and `LC_ALL` set.
      `sudo` neither asks for a password nor uses cached credentials, so a sudoers rule must let the current account run `<prefix>/bin/brew` as that
      account without a password. That rule is the permission: `--allow-elevation` is not needed, because nothing runs as root.
      A formula is installed with `brew bundle install --no-upgrade --file=-`, which reads its name from standard input, within one hour.
      `brew` can still update itself or clean up, because `sudo` passes no `HOMEBREW_*` variable. Set those in the `brew.env` of that account.
      A timeout or Ctrl+C can leave the `brew` of the other account running. `pwsh` is not searched in this prefix. Casks are not supported.
    - With `excludedOwner`, Homebrew is left out while that account owns the prefix and `brew`: one line says so, and the exit code does not
      change. A prefix of the current account is used as usual, one of a third account is an error, and the excluded account itself cannot use Homebrew.
    - No test runs a real `sudo` or Homebrew.
- **WinGet** is refused when the tool itself runs elevated, the opposite of apt: run `apply` for WinGet packages without elevation.
  On a system other than Windows, declared WinGet packages are an error. In both cases the other managers are still planned and applied.

`apply --execute` accepts the agreement of the WinGet source when it lists the installed packages; `plan` does not, so it can fail on an
account that never accepted it.

Everything else is listed as `unsupported`. The programs start in the home directory, so configuration files in the
repository do not change what is installed.

A file from `downloads.apt` is downloaded with `--execute` over HTTPS, up to 256 MiB, and refused when its SHA-256 differs. Root copies it into
a private directory, verifies that copy, compares the package name, version, and architecture that `dpkg-deb` reads from it with
the declaration, and installs that copy. Its dependencies come from the apt sources of the host, without recommended packages and
without removals.

A run that is killed can leave the directory `/var/tmp/apt-bootstrap.<id>`, which belongs to root, and a directory
`sharedkernel-packages-<id>` under the system temporary directory. Both are safe to delete when no run is active.

### Setup commands

An entry of `setup.commands` runs a program once for a state that no package manager owns. `unless` is the check: the command is needed until
its condition holds.

- **`plan`, `apply` without `--execute`, and a `review` that prints a plan run the program of `unless`.** The configuration chooses that
  program, so it must only read. They never run the program of `run`.
- `apply --execute` runs `beforePackages` after everything elevated and after the mise tools, before the packages of the account. It runs
  `afterPackages` at the end. The check runs again directly before `run`, which is skipped when the condition holds by then, and again after it.
  The step fails when the condition still does not hold.
- A `beforePackages` command that installs Homebrew makes its prefix known only to the later phases. Declare a command that uses a program of that
  prefix as `afterPackages`: in `beforePackages` it can be refused until the next run.
- A failed command does not stop the later steps and packages.
- `--manager` leaves setup commands out, like the mise tools and the PowerShell modules.

| Result of `unless` | No condition | `outputStartsWith` | `hasOutput` |
| --- | --- | --- | --- |
| Exit code 0 | Not needed | Needed unless the standard output starts with the text | Needed unless the standard output holds more than white space |
| Another exit code | Needed | Needed | Error |
| The program does not exist | Needed | Needed | Listed as needed; an error when it is still missing directly before `run` |
| It cannot start, a signal ends it, or it exceeds two minutes or the output limit | Error | Error | Error |

- An error means that the state cannot be read: `run` is not started, and the exit code is 2. An inventory that fails says nothing about what
  exists, and an initializer could then damage it. A check of the exit code or of the printed text is different: an incomplete tool fails
  such a check, and `run` completes it. Use `hasOutput` for every inventory.
- An exit code from 129 to 159 counts as the end by a signal.
- A missing program with an absolute path is expected from a package. When it is still missing directly before `run`, the step fails and `run`
  is not started. A missing program below `~/` is expected from `run` itself, except with `hasOutput`: an inventory without its program says
  nothing about what exists, so the step fails too.
- Both programs run as the current account in the home directory, with the search paths of `installation` before `PATH`, with an empty
  standard input. They get the environment of the caller, without its forge tokens. No shell reads the arguments, and nothing in them is expanded, also not `~`.
  The tool starts neither through `sudo`, but it cannot keep a program from starting `sudo` itself.
- `sudo -k` therefore runs after each started `run`, also after a failure or Ctrl+C. When it fails, no later program of the account is started, and
  the exit code is 2. It does not run when `/usr/bin/sudo` does not exist or cannot elevate. It does not follow `unless`, which must only read.
- A run that is elevated refuses setup commands, and so does Windows. Both are errors.
- Only your account or root may be able to change a program: the file, every link to it, and every directory from `/` down to them, under the rule of
  [Who may change the repository](#who-may-change-the-repository). In a Homebrew prefix that your account owns and that the declaration uses,
  the group may write to directories, because Homebrew sets them up so, but never to the program. The program and every link to it must there
  belong to your account itself, not to root. This is checked before each start.
- That exception trusts the group in part. Who can write to such a directory cannot make the tool start a file of another account, but can still
  replace an entry with something else that your account owns, such as another program or an older version. The check is by path, so an exchange between the check and
  the start is not excluded either. Keep only administrators in that group.
- With `brew.excludedOwner`, a command with a program below the prefix of that account is left out like its packages.
- `run` has no time limit, like every installer. Ctrl+C stops it. The step ends only when every program that holds its output has ended, so a
  background program must not keep the output of `run` open.
- The output is not printed. A failure shows the exit code and the first line of the standard error, without control characters.
- Put no secret in the arguments: `plan` and `apply` print those of `run`. Do not run a program that writes a secret to the first line of its standard error.
- `externals --execute` can provide the program of `run`. Run it before `apply`.

### Nix

The `nix` phase installs the upstream [Nix](https://nixos.org) release that the `nix` section pins, in multi-user daemon mode, and keeps its
daemon and the declared experimental features enabled. It supports only Linux x64 on a host that systemd manages. On any other host a declared `nix` section is an error and changes nothing. The phase reads the
host with `/usr/bin/stat`, `test`, `tail`, `sha256sum`, and `systemctl`, and unpacks with `tar` and `xz` from the system directories.

- A host has Nix when `/nix/var/nix/profiles/default/bin/nix` or a `nix` on `PATH` exists. Its release is not compared with `release`, and
  nothing upgrades or removes it. A `/nix` without a usable program is an error.
- The archive `nix-<release>-x86_64-linux.tar.xz` comes from `https://releases.nixos.org`, up to 256 MiB, or from `archiveDirectory` when it
  is there. It is unpacked only after it matches `archiveSha256`, and its `install` script starts only after that matches `installerSha256`.
- The two pins cover exactly the bytes of the archive and the unpacked file `install`. The rest of the unpacked tree, which includes the other
  scripts of the installer and the store that it copies as root, is not checked again before the installer runs. The tree is in a temporary
  directory that only the account can enter, so a process of the same account can change it in that time.
- The installer runs as the account with `--daemon --yes` and a fixed environment. It starts `sudo` itself and writes its progress to the
  standard output and the standard error of `apply`.
- An existing `/etc/nix/nix.conf` moves to `/etc/nix/nix.conf.<stateName>-before-install` while the installer runs, and then back with its
  owner, mode, and content. Up to two lines are appended to it: `build-users-group = nixbld`, unless it already ends with that line, and
  `extra-experimental-features = <features>`, when a declared feature is not in effect. When the installer fails before it creates `/nix`, the
  file moves back unchanged.
- An interrupted installation with a saved configuration is listed as `finish the interrupted Nix installation`, and the next `apply`
  finishes it. When the configuration, the program, or the socket unit is not what the installer leaves, the step fails and names the saved
  file, which stays. Only a saved configuration with the declared `stateName` is recognized, so a host on which another tool left an
  installation in progress needs the name that this tool used.
- The directory `/run/lock/<stateName>-nix-install` keeps two runs apart. A killed run can leave it, and the error of the next run names it.
  Delete it when no installation is running.
- `/etc`, `/etc/nix`, and the configuration files must belong to root, must not be writable for a group or others, and must be readable for
  the account. Otherwise nothing is changed.
- On a host with Nix, the pending steps are `enable and start nix-daemon.socket`, when neither the socket nor the service is enabled and
  active, and `enable <features> in /etc/nix/nix.conf`, which appends a line `extra-experimental-features`. Features that only the
  configuration of the account enables do not count. A daemon that does not answer is an error.
- Without `experimentalFeatures`, no feature is checked or enabled. A feature that the installed release does not know never takes effect. The
  line is then not appended a second time: the step fails with `<feature>: declared but not in effect`.
- The phase runs before `sudo -k` and before anything of the account is started. A `nix` that the account can replace could use the
  cached credentials. That is every `nix` that is only on `PATH`, and also the one of the default profile unless root owns `/nix`, `/nix/var`,
  `/nix/var/nix`, and `/nix/var/nix/profiles` and neither their group nor others can write to them.
- Such a `nix` is not started when an earlier phase of the same run used `sudo`. Its steps are then listed as still needed. An `apply` in which
  no earlier phase needs `sudo` runs them.
- When these directories do not meet that rule after the installer ran, or for an interrupted installation, the step fails and does not start `nix`.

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
- An installed tree also counts as installed when its digest is listed in `acceptedTreeSha256`. These values never apply to an archive
  that was just extracted, which must equal `treeSha256`.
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
    "apt": ["git", "libreoffice", "tool=1.2.3-1"],
    "cargo": ["ripgrep=14.1.0", "bat"],
    "npm": ["corepack"],
    "flatpak": ["org.telegram.desktop"],
    "snap": ["firefox"],
    "brew": ["wget", "firefox-esr"],
    "winget": ["Git.Git"]
  },
  "minimumReleaseAgeDays": 7,
  "installation": {
    "npm": "mise",
    "flatpakRemote": "flathub",
    "aptWithoutRecommends": ["podman-docker"],
    "searchPaths": [".cargo/bin", ".local/share/mise/shims"]
  },
  "sources": {
    "apt": [
      {
        "name": "vendor",
        "keyFile": "files/apt/vendor.asc",
        "keySha256": "0000000000000000000000000000000000000000000000000000000000000000",
        "uri": "https://packages.example.com/apt",
        "suite": "{codename}",
        "components": ["main"],
        "architectures": ["amd64"]
      }
    ],
    "flatpak": [{ "name": "flathub", "url": "https://dl.flathub.org/repo/flathub.flatpakrepo" }]
  },
  "prerequisites": { "apt": ["cargo", "flatpak", "snapd"] },
  "downloads": {
    "apt": [
      {
        "name": "tool",
        "version": "1.2.3-1",
        "architecture": "amd64",
        "url": "https://example.com/tool_1.2.3-1_amd64.deb",
        "sha256": "0000000000000000000000000000000000000000000000000000000000000000"
      }
    ]
  },
  "snapConnections": [{ "snap": "tool", "plug": "hardware-observe" }],
  "mise": { "tools": [{ "name": "node", "version": "24" }] },
  "brew": {
    "prefix": "native",
    "casks": ["firefox-esr"],
    "forbidden": ["telnet"],
    "disableAnalytics": true,
    "reportOutdated": true,
    "allowSudo": false
  },
  "powershellModules": [{ "name": "Pester", "minimumVersion": "5.7.1", "repository": "PSGallery" }],
  "nix": {
    "release": "2.30.0",
    "archiveSha256": "0000000000000000000000000000000000000000000000000000000000000000",
    "installerSha256": "0000000000000000000000000000000000000000000000000000000000000000",
    "experimentalFeatures": ["nix-command", "flakes"],
    "stateName": "sharedkernel",
    "archiveDirectory": ".cache/downloads"
  },
  "setup": {
    "commands": [
      {
        "name": "toolchain",
        "phase": "beforePackages",
        "unless": { "program": "~/.toolchain/bin/compiler", "arguments": ["--version"], "outputStartsWith": "compiler " },
        "run": { "program": "~/.local/share/bootstrap/toolchain-init", "arguments": ["-y"] }
      },
      {
        "name": "machine",
        "phase": "afterPackages",
        "unless": { "program": "/opt/homebrew/bin/vm", "arguments": ["list", "--quiet"], "hasOutput": true },
        "run": { "program": "/opt/homebrew/bin/vm", "arguments": ["init"] }
      }
    ]
  }
}
```

- The managers are `apt`, `cargo`, `npm`, `flatpak`, `snap`, `brew`, and `winget`. Each entry is a package name, or `name=version` to require
  exactly that version. A `winget` entry has no version, because WinGet reports no installed version that an exact requirement can be
  checked against. A `brew` version is compared with the installed one, and a difference is listed as `unsupported`, because Homebrew
  installs only its current version.
- `installation` and each of its settings are optional. `npm` is `npm` (the default, found on `PATH`) or `mise`, which
  makes every command read and install global packages with the npm that mise selects in the home directory, through
  `mise exec`, without installing tools. `flatpakRemote` names the system remote that applications come from; the default is
  `flathub`. `aptWithoutRecommends` lists apt packages installed without their recommended packages. `searchPaths` lists directories
  below the home directory that are searched before `PATH` for programs that run without elevation, and by those programs. They never
  affect a program that runs through `sudo`, nor `dpkg-query`, `flatpak`, `snap`, and `brew`. When the home directory is unknown, they are an error and are not used.
- `minimumReleaseAgeDays` is optional, a whole number from 0 to 3650, and read by `updates` only.
- **One owner per package.** A name that appears under two managers, or twice under one, is an error that names the
  package and the managers, and nothing is run. The owner is the name: a pin does not make two declarations different.
- `flatpak` covers the system installation only: an application installed for a user is reported as missing.
- Names are compared exactly, except WinGet identifiers, which are compared without case. Two spellings of one identifier are an error.
- `winget` covers the packages that `winget export` lists from the community source `https://cdn.winget.microsoft.com/cache`. A list from
  another source under that name is an error.
- Versions are compared as text, exactly. apt names include an architecture, such as `libc6:amd64`, when a bare name is
  ambiguous. A Homebrew formula with more than one installed version is an error until `brew cleanup` removes the old
  ones; brew prints nothing when it has nothing installed, which reads as an empty list.

### Sources, prerequisites, and tools

Every section below is optional. An unknown, repeated, or invalid property fails the command before anything runs, with its JSON path.
A plain identifier starts with a letter or digit and holds at most 100 letters, digits, `.`, `_`, and `-`. Remote, snap, plug, slot, and mise
names have the same length limit, versions have 128 characters, and Homebrew names 214. An address starts with `https://` in lower case and
holds at most 2048 printable ASCII characters, without spaces, backslashes, and user information.

| Property | Meaning |
| --- | --- |
| `sources.apt[].name` | A plain identifier that names the two installed files. |
| `sources.apt[].keyFile` | The signing key, relative to the repository root with `/` separators. It ends in `.asc` (armored) or `.gpg` (binary). |
| `sources.apt[].keySha256` | The SHA-256 of the key file, 64 hexadecimal digits. |
| `sources.apt[].uri` | An `https` address with the default port and without user information, query, or fragment. |
| `sources.apt[].suite` | A plain identifier, or `{codename}` for the `VERSION_CODENAME` of `/etc/os-release`. |
| `sources.apt[].components` | One or more plain identifiers. |
| `sources.apt[].architectures` | Optional: `amd64`, `arm64`, `armhf`, `i386`, `ppc64el`, `riscv64`, or `s390x`. Without it apt uses the architectures of the host. |
| `sources.flatpak[].name`, `url` | The remote and its `https` address, which ends in `.flatpakrepo`. |
| `sources.flatpak[].repositoryUrl` | Optional: the address that `flatpak remotes` shows for the remote. Without it, that is the directory of `url`. |
| `sources.flatpak[].sha256` | Optional: the SHA-256 of the file at `url`, 64 hexadecimal digits. |
| `prerequisites.apt` | Package names without a version. |
| `downloads.apt[]` | `name`, `version`, `architecture` (an architecture from above, or `all`), `url` (`https`), and `sha256`. `packages.apt` must hold the same `name=version`. Two architectures of one package are two entries. |
| `snapConnections[].snap`, `plug`, `slot` | The plug to connect. `slot` is optional, `<snap>:<slot>`, or `:<slot>` for a slot of the system; without it snapd chooses, and any connection of the plug counts. |
| `mise.tools[].name`, `version` | A plain tool name and a version that starts with a digit. `24` matches every `24.x`. |
| `brew.prefix` | `native` (the default): `/opt/homebrew` on arm64 macOS, `/usr/local` on x64 macOS, `/home/linuxbrew/.linuxbrew` on Linux. Or an absolute path. `brew` is `<prefix>/bin/brew`. |
| `brew.casks` | The entries of `packages.brew` that are casks. The others are formulae. A package that is installed as the other kind is an error. |
| `brew.forbidden` | Names that must be neither declared nor installed, also as a dependency. One that is stops every change of Homebrew. |
| `brew.disableAnalytics` | Whether `apply` turns the Homebrew analytics off; `false` by default. Without it they are not read. |
| `brew.reportOutdated` | Whether `plan` and `apply` list the installed packages with a newer version; `false` by default. |
| `brew.allowSudo` | Whether Homebrew itself may start `sudo`, which the installer of some casks needs; `false` by default. |
| `brew.serviceOwner` | Optional: the account that owns the prefix and as which `brew` runs. An account name has at most 64 ASCII letters, digits, `_`, and `-`, and starts with a letter or `_`. `casks` must then be empty, and `allowSudo` false. |
| `brew.excludedOwner` | Optional: the account whose prefix is left alone. It cannot be combined with `serviceOwner`. |
| `powershellModules[].name` | A module name without wildcards. Names are compared without case. |
| `powershellModules[].minimumVersion` | Two to four numbers. Any installed version from this one satisfies the entry. |
| `powershellModules[].repository` | The registered PowerShell repository to install from, such as `PSGallery`. |
| `nix.release` | The upstream release to install, three numbers. |
| `nix.archiveSha256` | The SHA-256 of `nix-<release>-x86_64-linux.tar.xz`, 64 hexadecimal digits. |
| `nix.installerSha256` | The SHA-256 of the file `install` in that archive, 64 hexadecimal digits. |
| `nix.experimentalFeatures` | Optional: names of lower-case letters, digits, and `-` that the system configuration must enable. Without it no feature is checked. |
| `nix.stateName` | Optional: a plain identifier in the paths of the saved configuration and the lock; `sharedkernel` by default. An interrupted installation is found only under the name that it started with. |
| `nix.archiveDirectory` | Optional: a directory, relative to the repository root with `/` separators, that is searched for the archive before a download. Nothing is written there, and an archive with another digest is an error. |
| `setup.commands[].name` | A plain identifier. At most 32 commands, each with its own name. |
| `setup.commands[].phase` | `beforePackages` or `afterPackages`. |
| `setup.commands[].unless.program`, `run.program` | An absolute path, or one that starts with `~/` for the home directory. At most 1024 characters, without empty, `.`, or `..` segments. |
| `setup.commands[].unless.arguments`, `run.arguments` | Optional: at most 64 texts of at most 4096 characters, without control characters. |
| `setup.commands[].unless.outputStartsWith` | Optional: 1 to 256 characters that the standard output must start with, compared exactly. |
| `setup.commands[].unless.hasOutput` | Optional: `true` when the standard output must hold more than white space. It cannot be combined with `outputStartsWith`. |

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
| `acceptedTreeSha256` | Archive | Optional: 1 to 8 tree digests of layouts that the tool gives its own directory after the installation. They are 64 hexadecimal digits, compared without case, all different, and different from `treeSha256`. An installed tree with one of them is not pending. The digests leave out `ignoredFiles` too. |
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
| 0 | Every declared package is installed, and no setup step is pending. |
| 1 | A setup step is pending, or a declared package is missing or at another version. Nothing else is wrong. |
| 2 | The result cannot be known: a package has more than one owner, the configuration is invalid or missing, another account can change it or a repository file that root installs, a tool is not on `PATH` or cannot be used on this host, WinGet or Homebrew would run elevated, Homebrew is not as declared, a signing key does not match its pin, a Flatpak remote has another address or no signature verification, a declared Nix cannot be installed or used on this host, the check of a setup command cannot be read or its program can be changed by another account, search paths are declared and the home directory is unknown, `--root` is not an existing directory, or a tool failed, ran too long, wrote too much, or printed something unreadable. |

For `apply` without `--execute` the codes are those of `plan`. With `--execute`, 0 means the second read found every
declared package and no pending step, and 2 means a step or change failed, was refused or is unsupported, or something is still
pending.

For `externals` without `--execute`, 0 means every external asset for this platform is installed as pinned, 1 means one would be
installed, and 2 means the configuration is invalid or missing, `--root` or `--home` is not an existing directory, the user
profile directory is unknown and `--home` is absent, or a target
cannot be read or cannot take its entry. With `--execute`, 0 means the second read found every asset installed, and 2 means
anything else.

For `updates`, 0 means every declared, installed, unpinned package, and with `--include-pinned` every pinned one, was checked and the decisions were printed, and 2 means the result
is unknown or incomplete: the network was not allowed, the age is missing or invalid, a tool is missing or unreadable, any
lookup failed, or a package or manager could not be checked. A `Block`
or `Hold` decision is information, not a failure.

## Limits

- `updates` cannot order versions, so a newest stable version that differs from the installed one is listed even when it is
  older.
- OSV answers for the exact versions that are asked about; an advisory that OSV does not know of is not found.

- A tool that leaves a background process holding its output open after it exits is an error; that background process is
  not stopped.
- `plan` reads the installed state and runs the checks of setup commands, and nothing else. A package that is installed by a second manager and not declared
  for it is not reported.
