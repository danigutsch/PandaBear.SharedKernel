# PandaBear.SharedKernel.GitHubApp.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

`dotnet github-app` gives an agent GitHub-signed commits and short-lived tokens without a signing key on a personal
account. A GitHub App holds the credentials; the tool stores them with owner-only modes, mints installation tokens
narrowed to named permissions, and replays local commits through the `createCommitOnBranch` GraphQL mutation, which GitHub
signs. It is a thin command line over [`PandaBear.SharedKernel.GitHubApp`](../../src/SharedKernel/SharedKernel.GitHubApp/README.md).
It adds no NuGet dependency beyond `System.CommandLine`.

Every command that writes previews unless `--force` is given. A secret never travels in an argument, and no message holds
key material or a token: the token goes to standard output or to an owner-only file, and a refused request is reported by
its status code.

## Set up the App

1. Create a GitHub App with the repository permissions Contents (read and write), Pull requests (read and write), and
   Metadata (read). No webhook is needed.
2. Generate a private key and download the `.pem` file.
3. Install the App on the repositories that agents work on, and note the App id and the installation id (the number at the
   end of the installation's settings address).
4. Store the credentials once on each machine:

```text
dotnet github-app init --app-id 123456 --installation-id 7890123 --private-key ~/Downloads/app.private-key.pem
dotnet github-app init --app-id 123456 --installation-id 7890123 --private-key ~/Downloads/app.private-key.pem --force --move
dotnet github-app status
```

## init

`github-app init --app-id <n> --installation-id <n> --private-key <pem> [--directory <dir>] [--move] [--force]`

- Checks that both ids are positive integers and that the file is an unencrypted RSA private key of at least 2048 bits
  before it writes anything.
- Creates the directory (default `~/.secrets/agent-vm`) with mode 0700 and `github-app.pem` and `github-app.json` with mode
  0600. Each file is staged under a unique name and published whole, so a failure leaves no partial secret, and a second
  file that fails removes the key the first one created.
- Never replaces an existing file without `--force`.
- `--move` deletes the source key file after the write. It refuses a source that is the destination key.

## status

`github-app status [--directory <dir>]`

Reports whether the directory and both files exist, their modes, whether the key parses (with its size) and whether the
settings parse. It exits 1 when a mode is wider than 0700 for the directory or 0600 for a file, when a file is missing, or
when the key or the settings do not parse. Modes are not checked on Windows.

## token

`github-app token [--directory <dir>] --permissions contents=write,pull_requests=write,metadata=read (--repository <name>... | --all-repositories) [--output <file>]`

Builds an RS256 JSON Web Token issued one minute in the past and valid for nine minutes, requests an installation token
that carries only the listed permissions and reaches only the named repositories (`--repository`, repeated; names without
the owner), or every repository of the installation with `--all-repositories`, and writes it to standard output. Capture it without an argument or a log:

```text
GH_TOKEN="$(dotnet github-app token --permissions contents=read,metadata=read --repository PandaBear.SharedKernel)" gh pr list
```

A permission is `name=level` with level `read`, `write`, or `admin`; the list must not be empty. Naming neither a repository nor
`--all-repositories`, or both, fails before any request. A refused request, a
missing credential file, a malformed key, and an answer without a token each fail with exit code 2.

`--output <file>` writes the token and a line feed to the file and prints only the path. The token is staged in a sibling
temporary file created with mode 0600 and renamed over the destination, so the file always has mode 0600 and a reader
sees the previous token or the new one, never a part of either. The directory must exist.

## Token file for a sandboxed agent

The private key can mint a token with every permission of the App on every repository of the installation, so it stays on
the host, in a directory that the sandbox cannot read. The host refreshes a token file that the sandbox can read, and the
agent publishes with that file. The file holds a token limited to the named repositories and permissions, valid for at
most one hour. The agent never reads the key.

On the host, a systemd user service writes the file and a timer runs it at login and every 45 minutes, which is more
often than the one-hour lifetime of a token.

`~/.config/systemd/user/github-app-token.service`:

```ini
[Unit]
Description=Refresh the GitHub App token file

[Service]
Type=oneshot
WorkingDirectory=%h/source/repos/PandaBear.SharedKernel
ExecStartPre=/usr/bin/mkdir -p -m 0700 %h/.cache/github-app
ExecStart=/usr/bin/dotnet github-app token --permissions contents=write,pull_requests=write,metadata=read --repository PandaBear.SharedKernel --output %h/.cache/github-app/token
```

`~/.config/systemd/user/github-app-token.timer`:

```ini
[Unit]
Description=Refresh the GitHub App token file at login and every 45 minutes

[Timer]
OnStartupSec=1
OnUnitActiveSec=45min

[Install]
WantedBy=timers.target
```

`WorkingDirectory` is a checkout whose tool manifest lists the tool, and `%h` is the home directory. Enable the timer
and write the first token:

```text
systemctl --user daemon-reload
systemctl --user enable --now github-app-token.timer
systemctl --user start github-app-token.service
```

The timer counts on a clock that pauses while the machine is suspended, so a token can expire across a suspend; start
the service again after a resume. The same command line works without systemd:

```text
dotnet github-app token --permissions contents=write,pull_requests=write,metadata=read --repository PandaBear.SharedKernel --output ~/.cache/github-app/token
```

In the sandbox, the agent publishes with the file, and `gh` uses the same token:

```text
dotnet github-app publish --repository danigutsch/PandaBear.SharedKernel --branch feat/example --base origin/main --head HEAD --token-file ~/.cache/github-app/token --force
GH_TOKEN="$(cat ~/.cache/github-app/token)" gh pr create --fill --head feat/example
```

The token needs `contents=write` for `publish` and `verify-live`, `pull_requests=write` for `gh pr create`, and
`workflows=write` when a published commit changes a file under `.github/workflows/`. Allow the sandbox to read the token
file and nothing of the credential directory.

## publish

`github-app publish --repository <owner/name> --branch <name> --base <ref> --head <ref> [--directory <dir> | --token-file <file>] [--force]`

Replays the local commits of `<base>..<head>`, oldest first, onto a remote branch, one API commit for each local commit,
with an installation token of `contents=write,metadata=read` that it mints for the repository, or with the token of
`--token-file`.

- With `--token-file <file>` it reads no credential directory and mints nothing. The file must have mode 0600 or narrower
  (not checked on Windows) and hold one token; white space around the token is ignored. A file that is missing,
  unreadable, empty, or readable by the group or by others fails with exit code 2 before any request. `--token-file`
  together with `--directory` is refused.
- A token file that GitHub refuses with status 401, 403, or 404 (expired, or without access to the repository) is
  reported by the status code with a hint to refresh the file. The token is never printed.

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
- Previews by default: it lists the commits and files and sends nothing.
- `--repo` is an alias of `--repository`.

GitHub signs a commit made this way when the request is authenticated as the App and names no author, committer, or
signature. The author is the App's bot account and the committer is GitHub; the tool cannot set either. A
`Co-authored-by:` trailer in the message body lists the person as a co-author on GitHub.

It fails closed, before it sends anything, naming the commit and the path, for what `createCommitOnBranch` cannot
express: a merge commit, a root commit, an executable file or an executable-bit change, a symlink, a submodule, and a
commit without file changes. File modes are not expressible, so a file always has mode 100644. Each `git` call has 30
seconds and reads at most 100 MiB, and each request has 30 seconds. Request size limits are GitHub's; a commit that is
too large fails at the API.

## verify-live

`github-app verify-live --repository <owner/name> [--directory <dir> | --token-file <file>] [--keep] [--force]`

Checks against the live service that the App's commits are verified. It mints a token narrowed to the repository, or
takes the token of `--token-file` under the same rules as `publish`, creates
the scratch branch `proof/github-app-<timestamp>` at the default branch tip, publishes two commits through the same code as
`publish` (an addition carrying a `Co-authored-by` trailer, then a rename), reads back each commit's signature, author, and
committer, and deletes the branch even when a step fails. `--keep` leaves the branch. Without `--force` it only previews.

It passes (exit 0) when both commits report a valid signature made by GitHub, the author is a bot account and the
committer is GitHub. Anything else exits 1 and prints the facts that differ; a failed step exits 2. Whether the trailer
appears in the commit's author list is printed as information and does not decide the result.

A pass shows that the App, its installation and its permissions produce verified commits. It does not exercise the rules
of the default branch, such as required signatures or pull request reviews, and it does not cover file modes, which the
API cannot express. Run it again when the App is installed on another repository, its key is rotated, or its permissions
change.

## Exit codes

| Code | Meaning |
| ---- | ------- |
| 0 | The command did what it was asked, or previewed it. |
| 1 | `status` found a problem, or `verify-live` found a commit that is not verified. |
| 2 | The command could not run: invalid input, a missing or malformed credential, an unusable token file, a refused request, a failed write. |
