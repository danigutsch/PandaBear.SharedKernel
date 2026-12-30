# PandaBear.SharedKernel.GitHubApp.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

`dotnet github-app` gives an agent GitHub-signed commits and short-lived tokens without a signing key on a personal
account. A GitHub App holds the credentials; the tool stores them with owner-only modes, mints installation tokens
narrowed to named permissions, and replays local commits through the GitHub API, which signs them. [`merge`](#merge) brings one published branch into another as a merge commit that GitHub makes and signs. A
commit that the App may not publish goes to the branch with a maintainer's own credentials through
[`add-commit`](#add-commit). It is a thin command line over [`PandaBear.SharedKernel.GitHubApp`](../../src/SharedKernel/SharedKernel.GitHubApp/README.md).
It adds no NuGet dependency beyond `System.CommandLine`.

Every command that writes previews unless `--force` is given. A secret never travels in an argument, and no message holds
key material or a token: the token goes to standard output or to an owner-only file, and a refused request is reported by
its status code.

## Set up the App

1. Create a GitHub App with the repository permissions Contents (read and write), Pull requests (read and write), and
   Metadata (read). No webhook is needed.
2. Generate a private key and download the `.pem` file.
3. Install the App on the repositories that agents work on, and note its client id or its App id. Both are on the settings
   page of the App.
4. Store the credentials once on each machine, in a directory of your choice. No command has a default for it: each one
   that reads or writes the credential files takes `--directory`, here `~/.local/share/github-app`. That example is not
   hidden from a sandboxed agent by default: add it to `deniedReadPaths` of the
   [sandbox tool](../SharedKernel.Sandbox.Tool/README.md#settings) and apply its settings, or name a directory that the
   sandbox already hides.

```text
dotnet github-app init --directory ~/.local/share/github-app --client-id Iv23example --private-key ~/Downloads/app.private-key.pem
dotnet github-app init --directory ~/.local/share/github-app --client-id Iv23example --private-key ~/Downloads/app.private-key.pem --force --move
dotnet github-app status --directory ~/.local/share/github-app
```

## Paths

An option that takes a file or a directory reads `~` and a leading `~/` as your home directory, also where the shell
leaves them in place, as in `--directory=~/x` or in quotes. Any other name after `~`, such as `~other/x`, is refused
with exit code 78; write `./~other` for a file with such a name. Any other relative path starts at the working
directory. The `tokenFile` key of a [settings file](#settings-file) accepts `~/` in the same way and no relative path.

## init

`github-app init --directory <dir> (--client-id <id> | --app-id <n>) [--installation-id <n>] --private-key <pem> [--move] [--force]`

- Needs one identifier of the App, its client id or its App id. Unless both the App id and the installation id are given, it
  authenticates with the key, reads the installations of the App from GitHub, in the preview too, and prints the two ids that
  it uses. An App with several installations needs `--installation-id`; the message lists their ids. An App without an
  installation, or without the named one, exits with 78.
- Checks that the numeric ids are positive integers and that the file is an unencrypted RSA private key of at least 2048 bits
  before it writes anything.
- Creates the directory of `--directory` with mode 0700, together with its missing parents, and `github-app.pem` and
  `github-app.json` with mode 0600. Each file is staged under a unique name and published whole, so a failure leaves no
  partial secret, and a second file that fails removes the key the first one created.
- Refuses, in the preview too and with `--force`, an existing directory that gives group or others a permission, with
  exit code 78. The set-group-ID and sticky bits give none and are accepted. It changes no mode; run `chmod 700` on the
  directory first. On Windows, a directory whose access control list lets an account other than yours, administrators, or the system in is refused, and a new one gets a list for your account only.
- Refuses in the same way a path with a symbolic link in it, the directory included. The parts checked are those below
  the home directory, or below the root for a directory outside it and for the home directory itself.
- Never replaces an existing file without `--force`.
- `--move` deletes the source key file after the write. It refuses a source that is the destination key.

## status

`github-app status --directory <dir>`

Reports whether the directory and both files exist, their modes, whether the key parses (with its size) and whether the
settings parse. It exits 1 when a part of the path is a symbolic link, the directory included, when the directory gives
group or others a permission, when the mode of a file is wider than 0600, when a file is missing, or when the key or the
settings do not parse. The parts of the path are the ones that [`init`](#init) checks. On Windows, the access control lists stand in for the modes.

`token`, `publish`, `merge` and `verify-live` refuse such a directory with exit code 78 before they read a credential
file or send a request:

```text
The directory '/home/example/.local/share/github-app' is refused: it has mode 0750, which lets group or others in; expected mode 0700.
```

A preview and a run with `--token-file` read no credential file and do not check the directory. The refusal does not cover
the modes of the two files; `status` reports them.

`github-app status --token-file <file> [--max-age <duration>]`

Judges a token file from its metadata and never opens it. It exits 1 and names the problem when:

- the file does not exist;
- a part of its path is a symbolic link, the file included. The parts are those below the home directory, or below the
  root for a file outside it;
- the mode of the file is wider than 0600 or its directory gives group or others a permission (on Windows, when either lets another account in);
- the file was last written longer ago than `--max-age`, or in the future.

The verdict rests on the path, the modes and the modification time. It does not check who owns the file, and whoever
can write the file can renew its time.

`--max-age` is a positive whole number with the unit `s`, `m` or `h`, such as `90s`, `40m` or `1h`. Without it any age
passes. `--token-file` reads no credential directory and is refused together with `--directory`.

```text
dotnet github-app status --token-file ~/.cache/github-app/token --max-age 40m
```

## token

`github-app token --directory <dir> --permissions contents=write,pull_requests=write,metadata=read (--repository <name>... | --all-repositories) [--output <file>]`

Builds an RS256 JSON Web Token issued one minute in the past and valid for nine minutes, requests an installation token
that carries only the listed permissions and reaches only the named repositories (`--repository`, repeated; names without
the owner), or every repository of the installation with `--all-repositories`, and writes it to standard output. Capture it without an argument or a log:

```text
GH_TOKEN="$(dotnet github-app token --directory ~/.local/share/github-app --permissions contents=read,metadata=read --repository PandaBear.SharedKernel)" gh pr list
```

A permission is `name=level` with level `read`, `write`, or `admin`; the list must not be empty. Naming neither a repository nor
`--all-repositories`, or both, fails before any request.

`--output <file>` writes the token and a line feed to the file and prints only the path. The token is staged in a sibling
temporary file created with mode 0600 and renamed over the destination, so the file always has mode 0600 and a reader
sees the previous token or the new one, never a part of either. The directory must exist.

### Settings file

`github-app token --directory <dir> --config <file> [--refuse-under <dir>]...`

`--config` reads the scope of the token and the file that receives it from a JSON file, so a scheduler runs one fixed
command line. It replaces `--permissions`, `--repository`, `--all-repositories` and `--output` and is refused together
with any of them.

```json
{
  "version": 1,
  "repositories": ["PandaBear.SharedKernel"],
  "permissions": { "contents": "write", "pull_requests": "write", "metadata": "read" },
  "tokenFile": "~/.cache/github-app/token"
}
```

| Key | Rule |
| --- | --- |
| `version` | `1`. |
| `repositories` | Repository names without the owner: at least one, at most 500 (the limit of one token request), each once, whatever its letter case. A name is 1 to 100 ASCII letters, digits, `.`, `_` and `-`, and does not start with `.` or `-`. |
| `permissions` | Permission name to `read`, `write` or `admin`; at least one. A name is lowercase ASCII letters and `_`, starts with a letter and has at most 64 characters. |
| `tokenFile` | An absolute path, or one that starts with `~/` for the home directory, without `.` or `..` parts and without a trailing separator. |

Every key is required. An unknown key, a repeated key, a `null` and a value outside these rules refuse the file. The
file itself must not be a symbolic link and is at most 1 MiB.

The token file must be the owner's alone, and the tool checks that before it sends any request:

- It is in a directory of its own under the home directory: not in the home directory itself and not outside it, which
  keeps it out of world-writable locations such as `/tmp`.
- It is not under the credential directory, nor under a directory named with `--refuse-under`, and its directory holds
  neither. Name there every directory that the reader of the token must not or cannot read, such as the ones a sandbox
  hides: a token in such a place is useless to that reader, and a token directory around such a place opens it. Paths
  are compared as written, letter case included, so on a file system that ignores case name the directories in the
  case they have on disk.
- It is not an existing directory.
- No existing part of the path below the home directory is a symbolic link, the file included.
- The directory is created with mode 0700 when it is missing, together with its missing parents. A directory that exists
  and gives group or others a permission is refused (on Windows, one that lets another account in).

The tool checks the path for a symbolic link again right before the write. After the write it reads the file back and requires that no symbolic link leads to it, that its mode is 0600 or
narrower, and that it holds the token of this run. Only then does it report success, so exit code 0 proves a newly
written owner-only file.

The settings file decides what every later token may reach. Keep it, the unit files and the tool where the reader of
the token cannot write: a reader that can change the settings widens its own next token.

## Token file for a sandboxed agent

The private key can mint a token with every permission of the App on every repository of the installation, so it stays on
the host, in a directory that the sandbox cannot read. The host refreshes a token file that the sandbox can read, and the
agent publishes with that file. The file holds a token limited to the named repositories and permissions, valid for at
most one hour. The agent never reads the key.

On the host, a systemd user service runs the tool with a [settings file](#settings-file), and a timer starts it at login
and at every full and half hour. A token lives one hour, so the file's token has at least half of its lifetime left
while refreshes succeed.

`~/.config/systemd/user/github-app-token.service`:

```ini
[Unit]
Description=Refresh the GitHub App token file

[Service]
Type=oneshot
UMask=0077
NoNewPrivileges=yes
TimeoutStartSec=120
ExecStart=%h/.dotnet/tools/github-app token --directory %h/.local/share/github-app --config %h/.config/github-app/token.json --refuse-under %h/.gnupg --refuse-under %h/.ssh
Restart=on-failure
RestartSec=5min
RestartPreventExitStatus=1 66 77 78
```

`~/.config/systemd/user/github-app-token.timer`:

```ini
[Unit]
Description=Refresh the GitHub App token file at login and every 30 minutes

[Timer]
OnStartupSec=15s
OnCalendar=*:00/30
Persistent=true

[Install]
WantedBy=timers.target
```

- `%h` is the home directory. `--directory` names the directory that `init` wrote. `ExecStart` names the tool as `dotnet
  tool install --tool-path ~/.dotnet/tools` installs it, so the unit needs no checkout and no shell. The tool's launcher
  looks for the .NET runtime in the global install locations; for a runtime elsewhere, add
  `Environment=DOTNET_ROOT=<directory that holds dotnet>` to the service.
- `Restart=on-failure` with `RestartSec=5min` repeats a run that failed for a reason that may pass, such as an
  unreachable GitHub (exit code 2 or 75). `RestartPreventExitStatus=` lists the [exit codes](#exit-codes) of failures
  that the same inputs repeat, so those wait for the next timer slot instead of a retry every five minutes.
- The schedule follows the wall clock and is persistent, so a slot missed while the machine was suspended or the user
  was logged out runs at resume or at the next login.

Enable the timer and write the first token:

```text
systemctl --user daemon-reload
systemctl --user enable --now github-app-token.timer
systemctl --user start github-app-token.service
```

Check on each machine that `systemd-analyze verify --user` prints nothing for both units, that
`systemctl --user list-timers github-app-token.timer` shows the next slot, and that the token file is fresh:

```text
dotnet github-app status --token-file ~/.cache/github-app/token --max-age 40m
```

The tests of this repository start no systemd and send no request to GitHub, so these checks are what proves the units
on a machine. For a failed refresh, read `journalctl --user -u github-app-token.service`: the tool writes one line that
names the reason, and never the token or key text.

The same command line works without systemd:

```text
dotnet github-app token --directory ~/.local/share/github-app --config ~/.config/github-app/token.json --refuse-under ~/.gnupg --refuse-under ~/.ssh
```

In the sandbox, the agent publishes with the file, and `gh` uses the same token:

```text
dotnet github-app publish --repository danigutsch/PandaBear.SharedKernel --branch feat/example --base origin/main --head HEAD --token-file ~/.cache/github-app/token --force
GH_TOKEN="$(cat ~/.cache/github-app/token)" gh pr create --fill --head feat/example
```

The token needs `contents=write` for `publish`, `merge` and `verify-live`, `pull_requests=write` for `gh pr create`, and
`workflows=write` when a published commit changes a file under `.github/workflows/`. Allow the sandbox to read the token
file and nothing of the credential directory.

## publish

`github-app publish --repository <owner/name> --branch <name> --base <ref> --head <ref> (--directory <dir> | --token-file <file>) [--force]`

Replays the local commits of `<base>..<head>`, oldest first, onto a remote branch, one API commit for each local commit,
with an installation token of `contents=write,metadata=read` that it mints for the repository, or with the token of
`--token-file`.

- With `--token-file <file>` it reads no credential directory and mints nothing. The file must have mode 0600 or narrower
  (on Windows, closed to other accounts) and hold one token; white space around the token is ignored. A file that is missing,
  unreadable, empty, or readable by the group or by others fails with exit code 66 before any request. `--token-file`
  together with `--directory` is refused, and so is a command line with neither, in the preview too.
- A token file that GitHub refuses with status 401, 403, or 404 is reported by the status code and the path of the
  file. The token is never printed.

- Creates the remote branch at the base commit when it does not exist; the base commit must exist on the remote. A branch
  that exists must already be at the base commit.
- Passes the id of the previous remote commit as `expectedHeadOid` on every commit, so a concurrent change fails the run.
- Maps the added and changed files of a commit to additions with their content, and its removed files to deletions. A
  rename is a deletion plus an addition. The first line of the message is the headline and the rest is the body.
- Stops at the first API failure and prints which commits were already published. A commit that GitHub rejects is
  reported with the error types of the answer, such as `STALE_DATA` when the branch changed or `FORBIDDEN`, and never
  with the answer itself.
- Deletes a branch that it created in the same run when the first commit fails, and says so; a branch that existed, or
  that already holds a published commit, stays. The deletion is one `updateRefs` mutation that requires the branch to
  be at the base commit still, so a commit that another writer added meanwhile is never removed. When GitHub does not
  delete the branch, or its answer does not confirm the deletion, the branch is left in place and the message says so.
- Warns on standard error, in the preview too, for each commit that changes a file under `.github/workflows/`: GitHub
  accepts such a commit only from a token with the `workflows` permission. The token that `publish` mints carries
  `contents=write,metadata=read`, so such a commit needs `--token-file` with a token of `workflows=write`. A rejection
  of such a commit names the permission.
- The same permission decides where a branch can start. GitHub answers HTTP 403 to the creation of a branch at a base
  commit whose workflow files differ from those of the default branch, when the token has no `workflows` permission.
  Use a base that holds the workflow files of the default branch: the default branch itself, or a published branch
  that was updated with it.
- After those warnings it prints the [`add-commit`](#add-commit) command line that previews adding the workflow commits with
  a maintainer's own credentials, such as `dotnet github-app add-commit --branch feat/example --commit <id>`. When such a
  commit also changes files outside `.github/`, a line before it names the commit and `--allow-outside-github`, which the
  maintainer then has to add. Publish the range without those commits first, so that the branch exists; `publish` itself
  leaves no commit out.
- Previews by default: it lists the commits and files and sends nothing.
- `--repo` is an alias of `--repository`.

GitHub signs a commit made this way when the request is authenticated as the App and names no author, committer, or
signature. The author is the App's bot account and the committer is GitHub; the tool cannot set either. A
`Co-authored-by:` trailer in the message body lists the person as a co-author on GitHub.

`createCommitOnBranch` cannot express a file mode. A commit that adds or changes an executable file, or changes an
executable bit, is made through the Git database endpoints instead: a tree with the files and their modes, and a commit
without an author, committer or signature, which GitHub signs the same way. A file that is not UTF-8 text needs one more
request. The branch moves to the commit with one `updateRefs` mutation that requires the branch to be at the previous
commit still, and only when the tree has the id of the local one and GitHub reports the commit as verified.

It fails closed, before it sends anything, naming the commit and the path, for what it cannot reproduce: a merge commit,
a root commit, a symlink, a submodule, and a commit without file changes. Each `git` call has 30 seconds and reads at
most 100 MiB, and each request has 30 seconds. Request size limits are GitHub's; a commit that is too large fails at the
API.

## merge

`github-app merge --repository <owner/name> --branch <name> --from <name> [--remote <name>] (--directory <dir> | --token-file <file>) [--force]`

Merges the remote branch `--from` into the remote branch `--branch` through `POST /repos/{owner}/{repo}/merges`, with an
installation token of `contents=write,metadata=read` that it mints for the repository, or with the token of
`--token-file` under the same rules as `publish`. GitHub makes the merge commit and signs it, and the branch moves
forward, so no forced update is needed.

Use it when a branch that the App published must take a later change of the branch below it, such as the upper branch
of a stack after a fix on the lower one. `publish` cannot do that, because it makes no commit with
two parents, and a rebase needs a forced update.

```bash
git fetch origin
dotnet github-app merge --repository danigutsch/PandaBear.SharedKernel --branch feat/upper --from feat/lower --token-file ~/.cache/github-app/token --force
```

- It reads both tips from the fetched branches of `--remote` (`origin` by default), so fetch first.
- It merges the two tips locally, without touching the working tree or a branch (`git merge-tree`, Git 2.38 or later).
  A merge with a conflict is refused before anything is sent: this command resolves none.
- A branch that already holds the other one is reported as nothing to merge. Without `--force` that is judged from
  the fetched branches alone; with `--force` the command first requires both remote branches to be at those tips, so
  a stale fetch fails. When GitHub answers that there is nothing to merge after the local check found something, the
  branch moved and the command fails.
- Without `--force` it prints both tips and the tree of the local merge, and sends nothing.
- With `--force` it first requires both remote branches to be at the tips that were read, and sends nothing when one
  is not. It then sends the commit id of the `--from` tip, not the branch name.
- The merges endpoint takes no expected commit of the receiving branch. A branch that moves between that check and the
  merge is found afterwards: the command fails unless the parents of the merge commit are the two tips.
- It fails unless the tree of the merge commit equals the tree of the local merge, and unless GitHub reports the merge
  commit as verified. In each of these failures the merge commit is already on the branch; the message names it.

GitHub merges a stack whose upper branch holds such a merge commit: `gh stack merge <stack> --squash` lands every pull
request of the stack at once.

## add-commit

`github-app add-commit --branch <name> --commit <ref>... [--remote <name>] [--allow-outside-github] [--force]`

Adds local commits to a branch that is already on the remote, with plain `git`, the credentials and the signing key of
the person who runs it. It uses no App token and reads no credential directory. It is for a commit that the App may not
publish, such as a change of a workflow file when the App has no `workflows` permission:

```text
dotnet github-app add-commit --branch feat/example --commit 1a2b3c4
```

Run it in your own terminal. The command stops with exit code 78 when its environment holds a variable that can select how
`git` signs, as the session of an agent does: `GIT_CONFIG_COUNT`, `GIT_CONFIG_PARAMETERS`, `GIT_CONFIG_GLOBAL`,
`GIT_CONFIG_SYSTEM`, `GIT_COMMITTER_NAME` or `GIT_COMMITTER_EMAIL`. `git` receives none of these variables, so it would
sign with your key instead of the selected one. The message names the variable and not its value, and the preview stops
too. Unset the variable when it is your own.

The command above previews. Add `--force` to push. It needs Git 2.43 or later, for the options of `git merge-tree` that it uses, and
says so when the installed one is older.

- Fetches the branch from `--remote` (default `origin`), makes each `--commit` again in the given order on top of its tip,
  and pushes the result. It never checks the branch out: `git merge-tree` computes the files and `git commit-tree` makes
  the commit. The checkout, the local branches and the worktrees stay as they are.
- Keeps the author, the author date and the message of each commit. The person who runs it is the committer. The commit is
  signed as `git` is configured when `commit.gpgSign` is `true`.
- Never overwrites a commit of the branch, with `--force` too: that option only turns the preview into a run. The new
  commits descend from the fetched tip. The push still passes `--force-with-lease` with that tip, because a plain push also
  succeeds when the branch was deleted or moved back after the fetch, and then brings back what was removed. With the lease,
  a branch that is not at the fetched tip refuses the push; run the command again.
- Refuses a commit that changes a file outside `.github/` with exit code 78, unless `--allow-outside-github` is given.
- Refuses a commit that conflicts with the branch and names the files, and a commit whose changes the branch already
  has. A change of a file that the branch renamed is a conflict too. A merge, a root commit and a commit without file
  changes are refused before the fetch.
- Prints the id of each new commit, then the signature of each as the local `git` configuration judges it: `none`, `good`
  with the signer, what is wrong with it, or `could not be read`, which does not fail the command. An unsigned commit is
  pushed; whether the branch accepts it is the remote's rule.
- Previews by default: it lists the commits and files, and neither fetches nor pushes.

The files of the remote branch are never written to disk as a working tree, so the hooks, filters, merge drivers and file
system monitor programs among them do not run, and its `.gitattributes` selects no filter or merge driver. The maintainer's
own configuration does apply. A program that it names with a relative path is looked up in the checkout that the command is
started in, so start it from a checkout whose files you trust. The maintainer's hooks for a fetch and a push run, such as
`reference-transaction` and `pre-push`. The hooks of a commit and a checkout, such as `pre-commit`, `commit-msg` and
`post-checkout`, do not. Submodules are neither fetched nor pushed, whatever `submodule.recurse`, `fetch.recurseSubmodules`
and `push.recurseSubmodules` say.

A stale remote-tracking ref whose name is a prefix of the branch, such as `origin/feat` for `feat/example`, makes the fetch
fail. `git remote prune <remote>` removes it.

`git` reads its configuration files, credential helpers and the SSH agent as usual. It does not receive `GIT_*` and
`SSH_ASKPASS` variables or forge tokens such as `GH_TOKEN`, and it does not ask for a user name or password. The fetch,
each merge, each new commit and the push have five minutes each, which leaves time for hooks and for a signing key that
asks for confirmation.

## verify-live

`github-app verify-live --repository <owner/name> (--directory <dir> | --token-file <file>) [--keep] [--force]`

Checks against the live service that the App's commits are verified. It mints a token narrowed to the repository, or
takes the token of `--token-file` under the same rules as `publish`, creates
the scratch branch `proof/github-app-<timestamp>` at the default branch tip, publishes two commits through the same code as
`publish` (an addition carrying a `Co-authored-by` trailer, then a rename), publishes one commit to a second scratch
branch `proof/github-app-side-<timestamp>` and merges it into the first through the same code as `merge`, reads back
each commit's signature, author, and committer, and deletes both branches even when a step fails. `--keep` leaves the
branches. Without `--force` it only previews.

It passes (exit 0) when the two commits and the merge commit report a valid signature made by GitHub, the author is a bot account and the
committer is GitHub. Anything else exits 1 and prints the facts that differ; a failed step exits with the code of its
failure. Whether the trailer
appears in the commit's author list is printed as information and does not decide the result.

A run that is canceled, as with Ctrl+C, still deletes each scratch branch that it created: the deletion does not stop
with the canceled command, and the tool waits up to 125 seconds for it before the process ends: at most four requests
of 30 seconds each. A scratch branch `proof/github-app-<timestamp>` or `proof/github-app-side-<timestamp>` stays behind
when its delete request fails or the process is killed before the request ends. A failed request is reported with the
name of its branch; check for both branches then, because one failure can hide the other, and delete them by hand.

A pass shows that the App, its installation and its permissions produce verified commits and a verified merge commit. It does not exercise the rules
of the default branch, such as required signatures or pull request reviews, and it does not cover file modes: `publish` checks the signature of
each commit with an executable file before it moves the branch. Run it again when the App is installed on another repository, its key is rotated, or its permissions
change.

## Failure messages

A failure is one line on standard error. A request that GitHub refused or that did not reach it adds a second line that
starts with `hint:` and says what that status usually means and what to check: an expired token or a wrong key for
401, a missing permission for 403, an installation or repository out of reach for 404, a repository outside the
installation for 422. The hint comes from the status alone. GitHub's answer is never printed, because it can repeat
parts of the request.

## Exit codes

| Code | Meaning | Worth a retry |
| ---- | ------- | ------------- |
| 0 | The command did what it was asked, or previewed it. | |
| 1 | `status` found a problem, or `verify-live` found a commit that is not verified. Also a command line that does not parse, such as `init` or `token` without `--directory`, a canceled command and an unexpected error. | No |
| 2 | Another failure: a file or directory could not be read or written, `git` failed, a commit cannot be published or added, a merge has a conflict or its merge commit fails a check, or GitHub's answer was not understood. | For `token`, yes |
| 66 | A credential is missing, unreadable or malformed: a credential file, the private key, or the token file of `--token-file`. | No, until the credential is fixed |
| 75 | GitHub was not reached: the transport failed, the request timed out, or GitHub answered HTTP 408, 429 or 5xx. | Yes |
| 77 | GitHub refused the request with another status: a wrong key or an expired token, a missing permission, an unknown installation or repository. | No, until the App, its installation or the token is fixed |
| 78 | A value is outside the rules: an option or a combination of options, `status`, `publish`, `merge` or `verify-live` with neither `--directory` nor `--token-file`, the settings file of `--config`, or a credential directory or a token file path that is refused. Also a commit that `add-commit` refuses because it changes a file outside `.github/`. | No |

Codes 66, 75, 77 and 78 have the values of `EX_NOINPUT`, `EX_TEMPFAIL`, `EX_NOPERM` and `EX_CONFIG` of `sysexits.h`.
