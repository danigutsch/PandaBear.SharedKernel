# PandaBear.SharedKernel.Forge.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

`dotnet forge` lands the pull requests of a Forgejo repository and creates the accounts of coding agents. Forgejo has no merge queue and no stack of pull requests,
so every pull request that is behind its base costs a rebase and a round of checks of its own. The tool gives both:

- `forge train` lands the open pull requests one after another and tests several behind branches with one round of checks.
- `forge stack` shows, submits, rebases and lands a stack: pull requests in a chain, the lowest onto the trunk and each
  other onto the branch of the one below it. A whole stack lands with one round of checks.

It is a thin command line over [`PandaBear.SharedKernel.Forge`](../../src/SharedKernel/SharedKernel.Forge/README.md) and
its Forgejo provider, [`PandaBear.SharedKernel.Forge.Forgejo`](../../src/SharedKernel/SharedKernel.Forge.Forgejo/README.md).
It adds no NuGet dependency beyond `System.CommandLine`. It runs on a workstation: it needs `git`, a clone of the
repository, and for a rebase the signing key of the account.

Every command previews unless `--force` is given. Exit code 0 means the command did what was asked, 1 means that it did
not (a pull request is parked, a stack did not land), and 2 means that it could not run: an invalid argument, a missing
or invalid configuration file, a refused or unanswered request, or a failed `git` call.

```text
dotnet forge train
dotnet forge train --force --watch --hours 8
dotnet forge train 42 --force
dotnet forge stack view 44
dotnet forge stack submit feat/parser feat/printer --force
dotnet forge stack restack 44 --force
dotnet forge stack land 44 --force
dotnet forge account create someone-agents --type agent --email someone-agents@example.com --forge https://forge.example.com --admin site-admin
dotnet forge account token create someone-agents --title agent-desk --scope read:user --scope write:repository --output agent-desk.token --forge https://forge.example.com --admin site-admin
```

`train` and `stack` run in a clone of the repository and name nothing else: the clone tells which forge and which
repository, and git holds the token.

## Common options

These options and the token below are for `train` and `stack`. [`account create`](#account-create) and
[`account token create`](#account-token-create) have their own.

| Option | Meaning |
| --- | --- |
| `--forge <url>` | The address of the Forgejo instance that hosts the repository. Without it, `https://<host>` of the remote. `github` is refused: the tool works only on Forgejo. |
| `--repository <owner/name>` | The repository whose pull requests are landed. Without it, the `owner/name` of the remote. |
| `--root <path>` | The clone, which holds the configuration file and the worktrees of the branches. Defaults to the current directory. |
| `--force` | Change the forge and the branches. Without it the command only previews. |

Without the two options, the forge and the repository are read from the URL of the remote that the configuration
names: `https://host[:port]/owner/name`, `ssh://[user@]host[:port]/owner/name` or `[user@]host:owner/name`, each with or
without `.git`. The port of an HTTPS URL is kept. The port of an SSH URL is dropped, because it says nothing about
HTTPS; pass `--forge` when the web address of the instance differs from its SSH host, or when the instance is behind
a sub-path. Any other URL is refused with a message that names the two options, and a remote on `github.com` is
refused because the tool works only on Forgejo: the forge is never assumed. Each command first prints one line
with the repository, the forge and where the token came from.

The token comes from the credential that git holds for the forge: the tool runs
[`git credential fill`](https://git-scm.com/docs/git-credential) for `https://<host>` and takes the password. With
`--forge`, the `FORGEJO_TOKEN` environment variable wins over it. The variable names no host, so it is used only
when that option says which instance it is for, and never for a forge that was read from a remote: a clone of a foreign
repository has a foreign remote. It never comes from an argument or from a file of the repository. To let git answer, give it a
credential helper for the instance in your own git configuration, not in the repository:

```text
git config --global credential.https://forge.example.helper <helper>
```

Use a helper that keeps the token in the secure storage of the operating system, such as
[Git Credential Manager](https://github.com/git-ecosystem/git-credential-manager); git discourages its own `store`
helper, which writes the token to a file as it is. The helper must answer a user name and a password; the password is
the token. The tool only reads: it never prompts, also not through Git Credential Manager, which it runs with
interaction off, stores nothing with `approve` and deletes nothing with `reject`. A preview of a public repository needs no token; a
command with `--force` refuses to start without one. The token needs write access to the repository. Every `git` call
runs without the variable, and a push uses the credentials of the clone. No message holds the token or an answer of
the forge: a refused request is reported by its method, its path and its status code.

## Which pull requests are handled

Green checks say that a change works, not that it is ready or that its author may land it. The tool therefore leaves
five kinds of pull request alone, and names them in its output:

- A pull request whose base is neither the trunk of the configuration nor the branch of another open pull request.
  The train moves one branch; land a pull request onto another branch on the forge.
- A pull request whose head or base name starts with a dash, because the name becomes an argument of `git`.
- A draft. To hold a pull request back, mark it as a draft: on Forgejo, start its title with `WIP:`. A draft is never
  merged, re-synced or put into a candidate, however green it is. It is not parked, so it does not fail a run, and a
  pull request stacked on it waits with it. A stack with a draft layer does not land.

- A pull request whose head is in another repository (a fork). Its author needs no write access, and its head name only
  looks like a branch of this repository. It is never merged, rebased, batched, closed or used as the base of a stack,
  and its head name never selects a branch to delete. Land it on the forge.
- A pull request that was pushed without a branch (`refs/pull/N/head`, the AGit flow), unless `acceptBranchless` is
  `true` in the configuration. Such a push needs read access only. Accept them only where everyone who can open a pull
  request may also land one.

Where pull requests without a branch are accepted, the forge identifies each by the topic it was pushed with, and a push
with another topic opens a second pull request with the same change. A re-sync therefore pushes under the topic that the
forge names, never under the name of a local branch; a pull request whose topic the forge does not tell is left alone.
After the push the pull request is read back: when its head is not the pushed commit it is parked, and another pull
request that carries that commit is parked too and not merged in that run.

The rules of the forge still apply to every merge: the tool sends no override, so a branch protection that requires
approvals refuses a merge that lacks them, and the pull request is parked.

## train

`forge train [--watch] [--detach] [--hours <hours>] [--interval <seconds>] [--force]`

Each round reads every open pull request, with the checks that the protection of its base requires, how far it is behind
its base, and whether it merges. Then it does one thing:

1. **Merge** one pull request that is green, mergeable and, where `requireUpToDate` is set, level with its base. A
   pull request whose title starts with one of `firstTypes` goes first, then the lowest number. The merge names the
   head that was judged, so the forge refuses it when the head moved meanwhile, and it deletes the head branch, which
   moves a pull request stacked on it to the trunk. One merge puts every other pull request behind, so the queue is read
   again.
2. **Batch**, unless `batchSize` is 1: when at least `batchSize` green pull requests are behind the trunk, or at least two
   and the queue has not changed for `batchWaitSeconds`, build a candidate. The candidate branch is the trunk plus one merge commit per member,
   built in a throwaway worktree and opened as a pull request, so the ordinary checks judge all members with one round.
   A green candidate lands with `candidateMergeStyle`, after each member is checked to be at the head that was merged
   in; then every member is closed with a comment and its branch is deleted. A red candidate is closed and its members
   are halved until the pull request that breaks them is found; that one goes back to its own round. A member that
   conflicts with the candidate is left out of it.
3. **Re-sync** one behind pull request by a local rebase onto its base, in the worktree of this clone that holds the
   branch, and push it with a lease on the judged head. The commits are signed as the account signs them, and a rebase
   whose commits are not signed is not pushed. A branch that no worktree of this clone holds is parked.
4. **Park** a pull request that cannot land: its required checks failed on a head that is level with its base, it
   conflicts, or the forge refused the merge. A park is a verdict about one head: the pull request is judged again as
   soon as its head moves. Parked pull requests do not hold the queue.

A pull request whose base is the head branch of another open pull request is stacked. It is held until the one below it
has landed, because merging it would move its commits into that branch and not into the trunk. Land a whole stack with
[`stack land`](#stack-land).

A failed check whose run was cancelled is waited out, and one whose run finished green on every job is re-synced once
before it is parked.

The train ends when the queue is clear or `--hours` (3 by default, at most 168) have passed. `--watch` keeps it running
until the time is up, to take the next pull request. `--interval` (60 by default, 5 to 3600) is the pause in seconds
after a round without a merge. It exits 0 when the queue is clear and nothing is parked.

One train runs per clone: a lock in the Git directory that all worktrees share. A second invocation does not wait. It
reports the round of the running train, marks the pull request of its own worktree, and exits 1 when that one is parked
or a branch outlived its pull request. `--detach` starts the train in a session of its own through `setsid`, so it
outlives the shell, and writes its lines to `merge-train.log` in that Git directory; `--log <path>` names another file
for a train in the foreground.

A session that has a signing key of its own, such as that of a coding agent, selects it with `GIT_CONFIG_COUNT` and the
variables that belong to it. The tool takes `gpg.format` and `user.signingkey` from there and no other setting. When the
variables are incomplete the command stops, because git would otherwise sign with the key of the account.

No hook of the clone runs in any `git` call of the tool. The candidate worktree holds the commits of pull requests, and
a hooks directory can be a tracked one.

`forge train <number> [--ignore-checks] [--force]`

Lands one pull request now and starts no train. It refuses a pull request that is stacked, conflicts, or is left alone
by the rules above. `--ignore-checks` lands it although its checks have not succeeded; the forge still applies its own
rules.

## stack view

`forge stack view <top>`

Shows the stack that ends at pull request `<top>`, bottom first, with the state of the checks, the distance to the base
and whether each layer merges. The stack is read from the open pull requests; nothing about it is stored.

## stack submit

`forge stack submit <branch>... [--force]`

Takes the local branches of a stack, bottom first. It pushes them in one atomic push without force, and opens a pull
request for each branch that has none: the first onto the trunk, each other onto the branch before it. Title and
description come from the newest commit of the branch. An existing pull request with another base is reported and not
changed.

## stack restack

`forge stack restack <top> [--old-base <object-id>] [--force]`

Rebases every layer, bottom first: the lowest onto the trunk, each other onto the new tip of the layer below it, from
the old tip of that layer, so only its own commits are replayed. Each layer is rebased in the worktree that holds its
branch, or in a throwaway worktree. All branches move in one atomic push, each only if the forge still has the head that
was read, so the forge never holds half a stack.

- The local branch of each layer must be at the head that the forge has, and its worktree must be clean.
- A conflict puts every branch back where it was and pushes nothing.
- Commits that are not signed are not pushed.
- After the lower part of a stack landed, the rest is restacked the same way: the forge has moved the lowest remaining
  pull request onto the trunk. When its parent landed as a squash, pass the old tip of the parent branch as
  `--old-base`, so the commits of the parent are not replayed.

## stack land

`forge stack land <top> [--hours <hours>] [--interval <seconds>] [--force]`

Lands the whole stack with one round of checks. The candidate branch is the trunk plus one merge commit per layer,
bottom to top; it is opened as a pull request and waited for. When its checks succeed and every layer is still at the
head that was merged in, the candidate lands, each layer is closed with a comment, top first, and the branches are
deleted. No layer is rebased, so no layer needs a round of its own, and the layers need no green checks themselves.

A layer that conflicts stops the command before anything is built. A red candidate, or one whose time is up, is closed
and its branch deleted, and the stack is left as it was. The command takes the lock of the train, because a running
train closes a candidate that it did not open.

## account create

`forge account create <name> --type agent --email <address> --forge <url> --admin <name> [--force]`

Creates an account. `--type` decides its rights, and `agent` is the only type so far. An agent is an account for coding
agents, so that the forge can tell their work from the work of a person. It is restricted, which means that it sees only
what it is added to. It has no administrator rights and can create no repository and no organization.

Forgejo knows administrators and restricted accounts, but not agents. The command therefore marks an agent with the full
name `<name> (agent)`, which people also see, and tells the accounts apart like this:

| Account | Administrator | Restricted | Full name |
| --- | --- | --- | --- |
| Administrator | yes | any | any |
| Agent | no | yes | `<name> (agent)` |
| User | no | any | any other |

The first line of standard input is the password of the administrator, from a pipe or a file. It is never an argument,
and the command refuses a terminal, which would show it. Pipe it from the program that keeps it:

```text
<print the password> | dotnet forge account create someone-agents --type agent --email someone-agents@example.com --forge https://forge.example.com --admin site-admin --force
```

- The new account gets a random password that is neither printed nor kept, so nobody can sign in with it. An
  administrator can set another one. Do not turn off the sign-in of the account: Forgejo then refuses its tokens and
  SSH keys too.
- Forgejo takes the limits on repositories and organizations only for an account that exists, so the command creates the
  account first and limits it second. When the second request fails, run the command again.
- An agent that exists with the same email is only limited again. An administrator, a user or an agent with another email
  fails the command, which names what the account is and does not change it. Do not change the full name of an agent.
- An administrator with two-factor authentication cannot be used, because the command sends no one-time code.
- The command creates no token, adds no key and gives no access to a repository.

## account token create

`forge account token create <name> --title <title> --scope <scope>... --output <path> --forge <url> --admin <name> [--force]`

Creates an access token for an agent that [`account create`](#account-create) made, and writes it to a new file. The
password of the administrator comes from standard input in the same way.

```text
<print the password> | dotnet forge account token create someone-agents --title agent-desk --scope read:user --scope write:issue --scope write:repository --output agent-desk.token --forge https://forge.example.com --admin site-admin --force
```

- The token is never printed. The output names its title, scopes and id, and the file.
- The file must not exist, and its directory must. On Linux and macOS only your account can read the file. On Windows it
  gets the permissions of its directory, so choose a directory that is closed to other accounts.
- When the file cannot be written, the command deletes the token again.
- `--scope` is `read:` or `write:` with `activitypub`, `issue`, `misc`, `notification`, `organization`, `package`,
  `repository` or `user`, and `write:` includes `read:`. At least one is required, because Forgejo can give a token
  without a scope every right. `all` and the scopes for administration are refused.
- The token reaches what the account reaches: give the account access to the repositories.
- Only an agent gets a token. For a person or an administrator with the name, the command fails and changes nothing.
- Forgejo refuses a title that the account already uses with HTTP 400. To replace a token, create one with a new title,
  use it, and delete the old one in the settings of the account or through the API.

## Configuration

`<root>/.config/sharedkernel-forge.json` holds the rules of the repository. Every property is required.

```json
{
  "version": 1,
  "remote": "origin",
  "trunk": "main",
  "candidatePrefix": "train/candidate-",
  "batchSize": 4,
  "batchWaitSeconds": 300,
  "firstTypes": ["fix"],
  "mergeStyle": "merge",
  "candidateMergeStyle": "fast-forward-only",
  "requireUpToDate": true,
  "acceptBranchless": false
}
```

| Property | Meaning |
| --- | --- |
| `remote` | The Git remote of the forge repository. |
| `trunk` | The branch that pull requests land on. |
| `candidatePrefix` | The start of the name of a candidate branch. An open pull request of this repository whose head starts with it and that the running train did not open is closed as left behind, so use the prefix for nothing else. |
| `batchSize` | The most pull requests in one candidate, and the number that starts one without waiting; 1 to 32. With 1 the train builds no candidate and re-syncs behind pull requests one at a time. Use 1 when the protection of the trunk requires approvals: a candidate is a new pull request, and the approvals of its members do not count for it. `stack land` builds its candidate with every value. |
| `batchWaitSeconds` | How long an unchanged queue of at least two candidates for a batch waits for more; 0 to 86400. |
| `firstTypes` | Conventional Commits types whose pull requests go first among those that are equally ready. |
| `mergeStyle` | How a single pull request lands: `merge`, `squash` or `fast-forward-only`. |
| `candidateMergeStyle` | How a candidate lands: `fast-forward-only` or `merge`. With `fast-forward-only` the trunk becomes exactly the commit that the checks judged, and the forge refuses the merge when the trunk moved; the repository must allow that style. A squash is not accepted, because it drops the commits that mark the members as landed. |
| `requireUpToDate` | Whether a pull request must contain the tip of its base before it lands. Set it when the protection of the trunk blocks outdated branches. Without it a behind pull request lands as it is, and nothing is batched or rebased. |
| `acceptBranchless` | Whether pull requests that were pushed without a branch are landed. |

The rebase style of the forge is not offered: it rewrites the commits on the server and returns them unsigned.
