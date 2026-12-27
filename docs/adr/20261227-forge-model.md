# Forge model: neutral contracts and no default forge

Date: 2026-12-27. Status: accepted.

The tools reach two kinds of forge, GitHub and Forgejo. A command line has to say which forge hosts a repository, and the libraries
have to check a repository name and a forge address before either becomes part of a request address. The choice is where those
contracts live, how a command line names a forge, and what a command does when it is given none.

## Decision

- **One place for the contracts that need no network.** `SharedKernel.Forge`, in the main repository, holds the forge kind
  (`ForgeKind`), the forge address (`ForgeAddress`), the repository name check (`RepositoryName`), and the `--repository` and `--forge`
  options (`RepositoryOption`, `ForgeOption`). It references no provider. A provider library (`SharedKernel.GitHub`,
  `SharedKernel.Forgejo` and the `*.GitHub` and `*.Forgejo` libraries of a feature) references it, never the reverse, and no library
  outside the providers references a provider to name a forge or a repository.
- **One repository name type.** `RepositoryName` accepts `owner/name` in the form that can add neither a path segment nor a query to a
  request address, which every repository of every forge has. The narrower rule of one forge is the same type asked with a
  `ForgeKind`, not a second type.
- **`--forge` names the forge.** Its value is `github` or the HTTPS address of a Forgejo instance, such as `https://codeberg.org`.
  GitHub has one address, so its name is enough; `https://github.com` is read as the same forge. A Forgejo instance has no name that a
  tool could know, so its address names it. An address is absolute HTTPS without user information, a query, or a fragment.
- **No forge is a default.** The option has no default value, and no command reads a missing `--forge` as GitHub or as Forgejo:
    - A command that works on more than one forge requires `--forge`. Without it the command line fails with
      `Option '--forge' is required.` before any request; `stage-candidate`, which takes a release or a local directory, fails with
      `Option '--repository' requires '--forge'.`
    - A command that works on one kind of forge and needs its address (`find-green-tree`, `upload-generic-package`,
      `verify-closing-issue`) requires `--forge` and refuses the other kind with a message that names `--forge`.
    - A command that exists for one forge only and needs no address says so in its name or its help and takes no `--forge`: the
      `github-app` tool, the `github` commands of `dotnet repo` other than `sync-labels`, and the workflow run commands of `dotnet ci`.
    - `dotnet forge` is the one tool that derives the forge: without `--forge` it reads `https://<host>` from the Git remote that its
      configuration names, because it always runs in a clone of the repository it lands. It fails, naming `--forge` and
      `--repository`, when the remote has no single URL or its URL names no forge repository, and it refuses a remote on a forge
      it has no provider for. No other command reads a remote.
- **The scaffolding option keeps its meaning.** `dotnet repo new --forge <github|forgejo>` chooses the paths and workflow syntax of
  a kind of forge and reaches no instance, so it takes the kind, not an address.

## Rejected alternatives

- **`--forgejo <address>` beside an implied GitHub**: the absence of an option selects a forge, so a Forgejo caller that loses the
  option sends its repository name to GitHub, and every neutral library that parses the option references the Forgejo provider.
- **Two options, `--forge <kind>` and `--forge-address <url>`**: GitHub would need one option and Forgejo two, and the pair could
  contradict each other.
- **Always derive the forge from the Git remote**: CI jobs stage and adopt candidates of another repository than the one they run in,
  and a clone of a foreign repository has a foreign remote, so a derived forge would decide where a token is sent.
- **A repository name type per forge**: a neutral library, such as the inventory or the shared options, then references one provider to check
  a name that belongs to neither.

## Cost

- Every caller of a command that reaches a release, a label store or a prerelease list names the forge, GitHub callers included.
  No other option name is accepted in its place.
- A third kind of forge cannot be told from a Forgejo instance by its address alone, so adding one changes the value form of
  `--forge` for that kind.
- `SharedKernel.Forge` references `System.CommandLine` for the two options, and a library that only checks a repository name, such
  as the inventory, receives the merge train with it.
