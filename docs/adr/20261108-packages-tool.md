# Packages tool

Date: 2026-11-08. Status: accepted.

A machine's packages come from several package managers, and the same program is often available from more than one of them (`ripgrep`
from apt and from cargo). Two managers that both own a package leave the machine in a state that neither can explain.
`dotnet syspackages plan` compares what a repository declares with what is installed and refuses a declaration in which a package has more
than one owner. The [packages tool README](../../tools/SharedKernel.Packages.Tool/README.md) and the
[engine README](../../src/SharedKernel/SharedKernel.Packages/README.md) describe the format, the readers, and the exit codes.

## Decision

- **One owner per package is a property of the type.** `DeclaredPackages` cannot be built with a name under two managers or twice under
  one, so every caller of the library gets the rule, not only the tool. The owner is the name: a version pin does not make two
  declarations different, and names are compared as written.
- **Installing is explicit, per privilege.** `apply` previews by default, installs only with `--execute`, runs `sudo` changes only with
  `--allow-elevation`, and reads the installed state again. Elevated programs start from fixed system paths. cargo and npm packages
  need an exact version.
- **Ambiguous installed state is an error, never a guess.** When Homebrew keeps several versions of a formula installed, the reader
  reports an error instead of picking the highest, as it does for a package listed twice.

## Rejected alternatives

- A one-owner check in the tool only: a library caller could build a declaration that breaks the rule.
- Picking the highest of several Homebrew versions. Homebrew orders versions by rules the library does not implement, the newest may not
  be the linked one, and a wrong pick would hide drift in a tool whose job is to report it.

## Cost

- A user must run `brew cleanup` before `plan` can read a formula with old versions installed.
- Differently named packages that provide the same program, such as the Ubuntu apt packages `firefox` and `thunderbird` that install the
  snap, are not seen as two owners. Declare such packages under one manager only.

## Deferred

- Installing Homebrew packages, apt vendor repositories, and downloaded Debian package files from the tool.
- Reporting a declared package that another manager also installs (an undeclared second owner).
