# PandaBear.SharedKernel.GitHubApp

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The engine of [`dotnet github-app`](../../../tools/SharedKernel.GitHubApp.Tool/README.md): GitHub App credentials, app
JSON Web Tokens, installation tokens, and replay of local commits through the GitHub API, which GitHub signs.
It uses only the base class library (RSA, `Base64Url`, `HttpClient`, `Utf8JsonWriter`), is trimming- and
NativeAOT-compatible, and references `PandaBear.SharedKernel.ConfigurationFiles`, `GitHub`, `IO`, and `Processes`. Requests go through the
forge HTTP core that the `PandaBear.SharedKernel.Repositories` providers compile too: 30 seconds for a request, at most
1 MiB of an answer, the headers of `GitHubApiClient.AddApiHeaders`, and failures that name a status code and never an
answer.

```csharp
using SharedKernel.GitHub;
using SharedKernel.GitHubApp;

var files = new CredentialFiles("/home/example/.local/share/github-app");
using var identity = files.Load();
using var client = GitHubApiClient.Create(new SocketsHttpHandler { AllowAutoRedirect = false }, new("my-agent", "1.0"), token: null);
var token = await InstallationToken.Mint(client, identity, TokenPermissions.Parse("contents=write,metadata=read"), TimeProvider.System, repositories: null, cancellationToken);
```

- `CredentialFiles` owns `github-app.pem` and `github-app.json` in the directory that the caller names. `Plan` validates
  the ids and the key and describes the writes; `Install` creates the directory with mode 0700 and each file with mode
  0600, staged and published whole through `SecureFile`, and removes a key it created when the second file fails. `Plan`,
  `Install` and `Load` refuse an existing directory that gives group or others a permission (on Windows, one that lets another account in) and a
  directory that is a symbolic link. `Inspect` reports existence, a directory that is a symbolic link, such a
  permission, a file mode wider than 0600, and whether the key and settings parse, without repeating key material.
  `Load` returns an `AppIdentity` that disposes the key; it does not check the modes of the two files.
- `AppInstallation.Find` authenticates as the App with its App id or client id and returns the App id and the installation id,
  for the only installation or for the one that the caller names.
- `InstallationToken.Mint` signs an RS256 token issued one minute in the past and valid for nine, requests an installation
  token that carries only the given permissions (and only the given repositories, when named), and returns it. Failures are
  `GitHubAppException` values whose messages hold a status code at most, never an answer body, a token, or key text.
  `StatusCode` holds the status of a refused request.
- `GitHubAppException.Failure` names the kind of every failure: `InvalidInput`, `Credentials`, `Refused` (GitHub answered
  and the same request meets the same answer), `Unreachable` (transport failure, timeout, HTTP 408, 429 or 5xx), or
  `Other`. A caller that retries uses it to stop on a failure that repeats.
- `TokenFile.Write` publishes a token to a file with mode 0600 through `SecureFile`, staged in a sibling temporary file and
  renamed over the destination. `TokenFile.Read` returns the token without surrounding white space and refuses a file that
  is missing, unreadable, wider than mode 0600, larger than 4096 bytes, or not exactly one token. A process that reads only
  this file publishes without access to the private key.
- `CredentialDirectory` reads or inspects the credentials of a directory only when no symbolic link above it leads there.
- `TokenFilePath` holds the rules of the place of a refreshed token file: a directory of its own below the home directory,
  which only the owner can use and which no symbolic link leads to. `Prepare` creates or refuses that directory,
  `RequireHolds` proves a written file, and `Inspect` reports modes and age without reading the token.
- `TokenSettings.Read` reads the scope of a token and its file from JSON and checks every value first. `HomePath.Resolve`
  makes a path absolute and reads `~` as the home directory.
- `SigningSelection.Refuse` refuses an environment whose variables can select the key that `git` signs with.
- `GitCommitReader` reads the commits of a range from a local repository and refuses, naming the commit and the path, merge
  commits, root commits, symlinks, submodules, and commits without file changes. `FileChange.IsExecutable` and
  `WasExecutable` hold the executable bit after and before the commit. It reads blobs as exact bytes. `git` runs as `GitStartInfo` describes it through a `BoundedProcessRunner`,
  with 30 seconds and at most 100 MiB of output for a call. `PlannedCommit.ChangesWorkflows` says whether a commit
  changes a file under `.github/workflows/`, which GitHub accepts only from a token with the `workflows` permission.
- `BranchPublisher` creates a missing branch at the base commit, requires an existing branch to be at the base commit, and
  creates one commit for each planned commit with `expectedHeadOid` set to the previous head. A failure after some commits
  throws `PublishFailedException` with the commits published so far. Its message names the error types that GitHub
  returned for a rejected commit, such as `STALE_DATA`, and the `workflows` permission when that commit changes a
  workflow file. When the first commit fails, a branch that the call created is deleted with one `updateRefs` mutation
  whose `beforeOid` is the base commit, so a branch that another writer moved is left in place; the message says which
  happened. The request names no author, committer, or signature. A commit that sets, keeps or drops an executable bit
  is made through the Git database endpoints, and the branch moves to it only when it has the tree of the local
  commit (`PlannedCommit.TreeId`) and GitHub reports it as verified.
- `BranchMerger` merges one remote branch into another through the merges endpoint, so that GitHub makes and signs
  the merge commit. It requires both branches to be at the commits that the caller read, sends the commit id and not
  the branch name, and fails when the parents of the merge commit are not those two commits. It resolves no conflict.
- `BranchCommitAdder` adds local commits to a branch that is already on a remote with plain `git` and the caller's own
  credentials and signing key, for commits that the App may not publish. `Read` refuses commits that change files outside
  `.github/` unless the caller allows them. `Add` fetches the branch, makes the commits again on its tip with
  `git merge-tree` and `git commit-tree`, and pushes them. It never checks the branch out, so no hook, filter or merge
  driver of the branch runs, and it needs Git 2.43 or later. The new commits descend from the fetched tip, so the push
  overwrites nothing; its `--force-with-lease` refuses a branch that was deleted, moved back or moved forward after the
  fetch. `ReadSignature` describes the signature of a commit as the local configuration judges it. Both refuse a commit id
  that is not a full hexadecimal id.
- `LiveVerifier` publishes two scratch commits to a temporary branch through `BranchPublisher`, merges a second
  temporary branch into it through `BranchMerger`, reads back the signature, author, and committer of each commit,
  and removes both branches even when a step fails. `LiveVerification.Passed` is true when the two commits and the
  merge commit are signed by GitHub, authored by a bot account, and committed by GitHub.

Modes are set and checked on Unix. On Windows, access control lists stand in for them: a new credential directory gets a list for
your account only, and `Plan`, `Install`, `Load`, `Inspect`, and `TokenFile.Read` refuse a directory or file that lets an account other
than yours, administrators, or the system in.

## Answers of GitHub

`RequestedTokenHandler` reads the answer to a token request before anything uses it. When the token can do more than the request named, its
`Problem` says so and the caller must not use the token.
