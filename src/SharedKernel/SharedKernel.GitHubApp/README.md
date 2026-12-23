# PandaBear.SharedKernel.GitHubApp

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The engine of [`dotnet github-app`](../../../tools/SharedKernel.GitHubApp.Tool/README.md): GitHub App credentials, app
JSON Web Tokens, installation tokens, and replay of local commits through `createCommitOnBranch`, which GitHub signs.
It uses only the base class library (RSA, `Base64Url`, `HttpClient`, `Utf8JsonWriter`), is trimming- and
NativeAOT-compatible, and references `PandaBear.SharedKernel.GitHub`, `IO`, and `Processes`.

```csharp
using SharedKernel.GitHub;
using SharedKernel.GitHubApp;

var files = new CredentialFiles(CredentialFiles.DefaultDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
using var identity = files.Load();
using var client = GitHubApiClient.Create(new SocketsHttpHandler { AllowAutoRedirect = false }, new("my-agent", "1.0"), token: null);
var token = await InstallationToken.Mint(client, identity, TokenPermissions.Parse("contents=write,metadata=read"), TimeProvider.System, repositories: null, cancellationToken);
```

- `CredentialFiles` owns `github-app.pem` and `github-app.json` in one directory. `Plan` validates the ids and the key and
  describes the writes; `Install` creates the directory with mode 0700 and each file with mode 0600, staged and published
  whole through `SecureFile`, and removes a key it created when the second file fails. `Inspect` reports existence, modes
  wider than 0700 or 0600, and whether the key and settings parse, without repeating key material. `Load` returns an
  `AppIdentity` that disposes the key.
- `InstallationToken.Mint` signs an RS256 token issued one minute in the past and valid for nine, requests an installation
  token that carries only the given permissions (and only the given repositories, when named), and returns it. Failures are
  `GitHubAppException` values whose messages hold a status code at most, never an answer body, a token, or key text.
  `StatusCode` holds the status of a refused request.
- `TokenFile.Write` publishes a token to a file with mode 0600 through `SecureFile`, staged in a sibling temporary file and
  renamed over the destination. `TokenFile.Read` returns the token without surrounding white space and refuses a file that
  is missing, unreadable, wider than mode 0600, larger than 4096 bytes, or not exactly one token. A process that reads only
  this file publishes without access to the private key.
- `GitCommitReader` reads the commits of a range from a local repository and refuses, naming the commit and the path, merge
  commits, root commits, executable files and executable-bit changes, symlinks, submodules, and commits without file
  changes. It reads blobs as exact bytes.
- `BranchPublisher` creates a missing branch at the base commit, requires an existing branch to be at the base commit, and
  creates one commit for each planned commit with `expectedHeadOid` set to the previous head. A failure after some commits
  throws `PublishFailedException` with the commits published so far. The request names no author, committer, or signature.
- `LiveVerifier` publishes two scratch commits to a temporary branch through `BranchPublisher`, reads back their signature,
  author, and committer, and removes the branch even when a step fails. `LiveVerification.Passed` is true when both commits
  are signed by GitHub, authored by a bot account, and committed by GitHub.

Modes are set and checked on Unix; on Windows the files are created without a mode and neither `Inspect` nor
`TokenFile.Read` checks modes.
