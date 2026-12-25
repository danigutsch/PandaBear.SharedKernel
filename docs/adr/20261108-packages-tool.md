# Packages tool

Date: 2026-11-08. Status: accepted.

A machine's packages come from several package managers, and the same program is often available from more than one of them (`ripgrep`
from apt and from cargo). Two managers that both own a package leave the machine in a state that neither can explain.
`dotnet syspackages plan` compares what a repository declares with what is installed and refuses a declaration in which a package has more
than one owner. The [packages tool README](../../tools/SharedKernel.Packages.Tool/README.md) and the
[engine README](../../src/SharedKernel/SharedKernel.Packages/README.md) describe the format, the readers, and the exit codes.

Some programs come from no package manager, only as a release archive or a single executable. `dotnet syspackages externals` installs
those from a second declaration with the same preview and exit codes.

## Decision

- **One owner per package is a property of the type.** `DeclaredPackages` cannot be built with a name under two managers or twice under
  one, so every caller of the library gets the rule, not only the tool. The owner is the name: a version pin does not make two
  declarations different, and names are compared as written. WinGet identifiers are the exception, because WinGet ignores their case.
- **Installing is explicit, per privilege.** `apply` previews by default, installs only with `--execute`, runs `sudo` changes only with
  `--allow-elevation`, and reads the installed state again. Elevated programs start from fixed system paths. cargo and npm packages
  need an exact version.
- **Homebrew comes from its prefix, never from `PATH`.** The prefix and `brew` must belong to the current account, which is not root, so
  neither a planted program nor the installation of another account is started. The home directory must belong to it too, because `brew`
  reads settings there, and no `HOMEBREW_*` variable of the caller is passed on. A forbidden package or one of the wrong kind stops every
  Homebrew change, and an undeclared one is only reported.
- **PowerShell may come from the Homebrew prefix.** A `pwsh` that Homebrew installs in a run is often not on the `PATH` of that run. The prefix is
  searched for `pwsh` only, when the account owns it, and never for a program that runs elevated.
- **WinGet never runs elevated.** An installer that a package brings asks for elevation itself when it needs it. Its declaration has
  no versions: WinGet reports no installed version that an exact requirement can be checked against.
- **PowerShell modules are a setup phase, not a package manager.** They need a minimum version, while a package entry requires an exact
  one. Declared values reach PowerShell as arguments of a fixed script.
- **One declaration prepares the host.** Package sources, prerequisite packages, Flatpak remotes, mise tools, the use of Homebrew,
  PowerShell modules, and snap connections are optional sections of the same file, and `apply` runs them as ordered phases around the
  packages. Remotes follow the prerequisites, because a prerequisite can install Flatpak. A phase is read when it begins, so one run can
  start from a host without package managers.
- **All elevated work comes first, and then `sudo` forgets its credentials.** mise, npm, cargo-binstall, Homebrew, and PowerShell run downloaded
  code in the same terminal session, where `sudo` would accept the cached credentials without a password. When `sudo -k` fails, none of
  them is started. Homebrew with `allowSudo` is the exception that the user asks for.
- **An elevated program inherits no environment.** `sudo` starts it through `env -i` with a fixed `PATH` and locale, because not every `sudo`
  policy resets the variables of the caller.
- **Root installs only what it verified in its own directory.** A signing key and a downloaded package file are pinned by SHA-256. Root
  copies them into a private directory and checks there that each copy is a regular file with the pinned content, because the account that
  started the run could exchange its own file or put a link in its place.
- **Search paths apply without elevation only.** A directory below the home directory is writable by the user, so it never selects a
  program that runs through `sudo`.
- **An existing Flatpak remote is never changed.** Another address under the declared name, or a remote without signature verification, is an
  error for the user to resolve. An added remote is read back by the same rule. The pin of its description is optional, because vendors
  change these files; without a pin the trust is HTTPS only.
- **A downloaded package takes its dependencies from the apt sources of the host.** Only the declared file is pinned; apt authenticates the rest.
- **Ambiguous installed state is an error, never a guess.** When Homebrew keeps several versions of a formula installed, the reader
  reports an error instead of picking the highest, as it does for a package listed twice.
- **External assets are pinned twice.** An entry holds the SHA-256 of the download and the digest of what is installed. The first is
  checked before anything reads the content, the second makes the plan possible without the network and detects drift. The
  declaration is a separate file, because an asset has an address and pins instead of an owning package manager.
- **Accepted layouts describe installed trees only.** Some programs rearrange their own directory on first use. A declaration can list the
  digests of these layouts, so that they are not replaced on every run. A fresh extraction must still equal its one pin, and a change that is
  not listed is still drift.
- **External decoders run only on pinned content.** .NET has no xz or bzip2 decoder, so the programs `xz` and `bzip2` decode these
  formats after the download passed its pin, each with a time and an output limit and without the forge tokens of the host.
- **Replacing never deletes a tree.** A target can hold a directory that no earlier run installed. The preview marks an occupied
  target as `replace`, and the previous tree is kept beside the new one for the user to delete.

## Rejected alternatives

- A one-owner check in the tool only: a library caller could build a declaration that breaks the rule.
- Picking the highest of several Homebrew versions. Homebrew orders versions by rules the library does not implement, the newest may not
  be the linked one, and a wrong pick would hide drift in a tool whose job is to report it.
- A NuGet package that decodes xz and bzip2: a dependency that parses downloads in the process, for two formats that a program on the
  machine already decodes.

## Cost

- A user must run `brew cleanup` before `plan` can read a formula with old versions installed.
- Differently named packages that provide the same program, such as the Ubuntu apt packages `firefox` and `thunderbird` that install the
  snap, are not seen as two owners. Declare such packages under one manager only.
- A source, remote, or connection that leaves the declaration stays on the host.
- Every repaired or updated archive leaves its previous tree on disk until the user deletes it.

## Deferred

- Reporting a declared package that another manager also installs (an undeclared second owner).
