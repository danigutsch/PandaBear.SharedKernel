# PandaBear.SharedKernel.Repositories

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Forge-neutral repository governance. It reads the consumer configuration in `.config/sharedkernel-repo.json`,
plans and applies the managed baseline files and Git settings, starts new repositories, keeps the roadmap model under
`roadmap/`, and verifies repository content. The `dotnet repo` tool is a command-line wrapper over this
package and its providers; its
[README](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/tools/SharedKernel.RepoConfig.Tool/README.md)
documents the configuration format and every check.

## Usage

```csharp
using SharedKernel.Repositories;

var links = await LinkVerifier.Verify(rootPath, [], cancellationToken);
foreach (var issue in links.Issues)
{
    Console.Error.WriteLine($"{issue.Path}: {issue.Message}");
}
```

- **Configuration:** `ConsumerConfigurationFile` names the file and parses its `lockExemptProjects`; the verifiers and
  `RepositoryBaseline` read their own sections and throw `InvalidOperationException` for a missing or invalid one.
- **Verifiers** return `VerificationIssue` lists in path order: `LinkVerifier` (with the scanned file count),
  `GherkinVerifier`, `JsonVerifier`, `TextEncodingVerifier`, `LineEndingVerifier`,
  `DependabotIgnoreVerifier`, and `LicenseExceptionVerifier` (with the approved package URLs).
- **Baseline and new repositories:** `RepositoryBaseline.Verify` and `Apply` plan the managed files and Git settings
  and write them in one rollback batch; `RepositoryScaffold.Run` writes a new repository's baseline, configuration, and
  Git setup from `RepositoryFeature` and `RepositoryLanguage`. Both report to the writers they are given and return 0
  or 1.
- **Security:** `RepositorySecurity.Run` verifies `.config/security-baseline.json` and, with a report directory, runs
  `SecurityScanner` (Gitleaks); it returns 0 clean, 1 findings, 2 invalid input, or 3 scanner failure.
- **Roadmap:** `RoadmapProject` loads and queries the items, `RoadmapVerifier` checks the structure and graph,
  `RoadmapInitializer` creates the missing files from `RoadmapTemplates`, and `RoadmapConfigSetter` sets a value.
  `RollbackFileWriteBatch` and `AtomicFileWrite` write several files atomically under a lock, and
  `RoadmapGitRepository` reads Git state through bounded, time-limited processes that never receive a forge token.
- **Git:** every other Git call of the package (the baseline's `git config`, the tracked-file listings of the verifiers,
  `RoadmapGitRepository`, and `TextEncodingVerifier`) starts Git from `GitStartInfo` of
  `PandaBear.SharedKernel.Processes` and runs it through `BoundedProcessRunner.Capture`: no prompt, no askpass program,
  forge token, or inherited `GIT_*` variable, at most 64 KiB of standard error and a per-command standard output limit,
  and 30 seconds per call. `TextEncodingVerifier` reads blobs through one `git cat-file --batch` session, which gets 30
  seconds for each blob.
- **Signing for an agent:** `CommitSigner.SignHead` and `SignBranch` sign with the key of the person who runs them, and
  `SigningKeyProvisioner.Create` creates a signing key for an agent. A run that applies needs the review value of a
  preview, a SHA-256 of everything that it showed, and is refused when anything differs. The signing calls deliberately
  start Git with the configuration, signing agent and credential helper of the person instead of the isolated start above,
  but without forge tokens and without `GIT_*` variables that select another repository. They treat the checkout as
  untrusted: a key, trust, program, alias, credential, include, Git LFS setting or address rewrite in the configuration of the
  repository is refused, and so is a trusted keys file, an SSH key, a file of the person's own configuration or a program that this configuration names inside it,
  directly, through a link or after a launcher such as `env` or `sh`. The rest of a shell command is not checked.
  Start the calling program from outside the checkout. Git 2.34 or later is needed, and a shallow repository is refused. Programs are not looked up in the repository, and no
  file of the working tree is compared, so no filter runs. Hook files, a file system monitor and push options are turned
  off, also those of the person. What remains is the person's own configuration, such as the signing program, the
  credential helper and the SSH command. A signature counts only when the selected key made it and is trusted with a known
  validity, and the push goes only to an `https` or SSH address. A remote-tracking base must be in the branch that its
  remote reports. A base that is a commit id, or that is on another remote and not confirmed by the push remote, gets a
  warning in the preview. An address, branch or reference that is too long to review is refused, and so is such a committer. The push replaces only the reviewed remote
  commit, or creates a branch that does not exist, under the name of the local branch and only on a remote that has a default branch. Output is limited to 1 MiB for each stream, a local call to 30 seconds, and signing or a call to the
  remote to five minutes.
- `GitIndexFile.List` snapshots the regular staged files matching a set of Git pathspecs. It rejects a selected symbolic link, submodule or unresolved merge. A pre-commit hook can pass its active `GIT_INDEX_FILE` explicitly, including the temporary index of a partial commit. Call `Read` with a byte limit to obtain the captured blob after concurrent changes to the index or working tree. Git reads the object locally with replacement objects disabled.
- `GitHistorySnapshot` prepares a disposable working directory for a local history scanner. Supply a trusted absolute Git executable and a complete local SHA-1 checkout. Select all fetched branches and tags, an event's commit range, or a push with a previous tip that may be missing. The snapshot verifies object connectivity and reports the revision and commit count. Keep the checkout's objects available while using the snapshot and dispose it after the scan.
- **Forge seams:** `IRepositoryLabelStore` is a repository's labels on a forge, and `RepositoryLabelSync` creates and
  updates the configured labels through it and never deletes one. `IRepositoryIssueStore` lists, reads, labels and
  comments on issues, and `IRepositoryPullRequestStore` finds the pull request of a branch, opens drafts, marks one ready,
  reads the checks of a commit and merges. `ReadChecks` answers `None` for a commit without checks, which is not `Passed`.
  `Merge` names the commit that the branch must be at, so a commit that someone else pushed is never merged; a moved head
  and a refusal of the forge are results (`HeadMoved`, `Refused`), not exceptions. A provider
  package, `PandaBear.SharedKernel.Repositories.GitHub` or `PandaBear.SharedKernel.Repositories.Forgejo`, implements the
  seams for its forge. Treat the text of issues as untrusted: anyone who can open one writes it.
- **Webhooks:** `WebhookSignature.IsValid` checks the `X-Hub-Signature-256` header that GitHub and Forgejo both send
  against the raw request body. It does not detect a delivery that is sent again.
- **Work for coding agents:** `WorkItemReader.Read` decides whether an issue is ready for an agent: open, labelled
  `agent: ready`, opened by an allowed account, with a `Goal` section and at least one checkbox under
  `Acceptance criteria`. `WorkItemReading.Explain` returns a comment that says what is missing. HTML comments, link
  reference definitions and invisible characters are removed, also inside code, because readers of the page do not see
  them. The remaining text is still untrusted.
  `WorkItemLabels.All` holds the labels, which `RepositoryLabelSync` can write without a checkout.

### Agent settings

`AgentConfigurationFile` reads `.config/sharedkernel-agents.json`. Read it from the default branch, never from the changes
of an agent, because it decides what runs:

```json
{
  "version": 1,
  "image": "registry.example/sdk:11.0@sha256:<64 hexadecimal digits>",
  "setup": [["dotnet", "restore", "--locked-mode"]],
  "test": ["dotnet", "test", "--no-restore"],
  "testPaths": ["tests"],
  "checks": [{ "name": "format", "command": ["dotnet", "format", "--verify-no-changes"] }]
}
```

Every property above is required; `setup` and `checks` may be empty. A command is a program and its arguments, and no
shell interprets it. `testPaths` names directories and files, without wildcards.

Version 2 adds optional properties for what only the repository knows:

```json
{
  "version": 2,
  "ecosystems": ["dotnet"],
  "riskPaths": { "auth": ["src/App/Auth/**", "**/*Token*.cs"] },
  "scans": [{ "name": "analyzers", "command": ["dotnet", "build", "--no-restore"], "sarif": "artifacts/build.sarif" }],
  "restoreHosts": ["packages.example.org"],
  "skills": { "disabled": ["legacy-notes"] }
}
```

| Property | Meaning |
| --- | --- |
| `ecosystems` | The package ecosystems, in place of the ones that `RepositoryEcosystem.Detect` finds. |
| `riskPaths` | Classes of files whose change needs more care, each with `RepositoryGlob` patterns. `AgentConfiguration.RiskClasses` returns the classes of a path. |
| `scans` | Scanners that run on a change. Each command writes SARIF 2.1.0 to the path in `sarif`. |
| `restoreHosts` | Hosts beside the registries of the ecosystems that restoring packages needs: DNS names in lower case, without a scheme, a port or a wildcard. |
| `skills.disabled` | Names of skills that agents are not offered for this repository. |

A version 1 file that uses one of them is refused. The file can only describe and narrow: `restoreHosts` is a request,
and whoever runs the agents decides whether a host is allowed. A `RepositoryGlob` pattern is a relative path in which `*`
stands for any characters of one segment, `?` for one character, and a segment `**` for any number of segments, with at
least one at the end (`src/**` is everything below `src`). Patterns match whole paths without regard to case.

### Ecosystems

`RepositoryEcosystem.Detect` names the package ecosystems of a repository from the paths of its files: `dotnet`
(`*.csproj`, `*.slnx`, `global.json`), `npm` (`package.json`), `python` (`pyproject.toml`), `rust` (`Cargo.toml`) and `go`
(`go.mod`). A marker file below a directory that conventionally holds the code of others, such as `node_modules`,
`vendor`, `third_party` or `testdata`, does not count. Pass the files of the default branch, so that a change cannot add
or hide an ecosystem.

### Git for work that cannot be trusted

`IsolatedGitRepository` gives a coding agent a directory with files but without a `.git` directory. The repository data
is somewhere else, so the agent cannot add hooks or settings that your Git would run:

```csharp
var git = new IsolatedGitRepository("/srv/runs/12/data.git");
var remote = new GitRemote(new Uri("https://forge.example/owner/name.git"), token);
var start = await git.Fetch(remote, await git.DefaultBranch(remote, ct), ct);
await git.Switch("/srv/runs/12/files", from: null, to: start, ct);

// The agent works in /srv/runs/12/files.

var (commit, putBack) = await git.Commit("/srv/runs/12/files", start, "Add CSV export", author, canChange: path => !path.StartsWith("tests/"), ct);
await git.Push(remote, commit, "agent/csv-export", ct);
```

- `Commit` puts back every changed file that `canChange` refuses, in the commit and in the directory, and names it in
  `PutBack`. A directory with a `.git` entry or a name that is not valid UTF-8 is refused, at any depth.
- `Push` only creates a branch. It never changes one that has another commit.
- The token goes to Git through its environment, not its command line, and does not follow redirects. Git settings,
  ignore files and credentials of the machine are not used, so `CertificateAuthorities` names the file with the
  certificate of a local forge.
- Compare commits, not directories, to find out what changed: files that Git ignores are in no commit and not in
  `PutBack`, and an agent can add ignore files. `Switch` a clean directory to the commit to check it without such leftovers.
- The attributes of the parent commit decide how files are read and put back, so new attributes cannot hide a change.
- `Diff` ignores `.gitattributes`, so a change cannot hide a file there. Git only names a file with null bytes.
- Only the latest commit is downloaded. A commit with a submodule is refused, and Git LFS files are pointers.
- Use a repository for one operation at a time. Work that was stopped halfway does not block the next one.

### Retired signing keys

`RetiredSignerVerifier.Run` checks that an OpenSSH allowed signers file no longer trusts a lost or compromised key, as
`dotnet repo verify-retired-signer` does; see the
[tool README](../../../tools/SharedKernel.RepoConfig.Tool/README.md#verifying-a-retired-signing-key).

`SignerLabelVerifier.Run` checks that the key comments of an allowed signers file follow a naming pattern, as
`dotnet repo verify-signer-labels` does; see the
[tool README](../../../tools/SharedKernel.RepoConfig.Tool/README.md#verifying-signer-labels).

### Closing issues of pull requests

`ClosingIssueVerifier.Run` checks that a pull request names an open issue that merging it closes, as
`dotnet repo verify-closing-issue` does; see the
[tool README](../../../tools/SharedKernel.RepoConfig.Tool/README.md#requiring-a-closing-issue). It reads the pull
request and the referenced issues through `IPullRequestIssueSource`, which a provider package implements for its forge.

### Scanner reports

`SarifReport` reads a scanner report in [SARIF 2.1.0](https://docs.oasis-open.org/sarif/sarif/v2.1.0/sarif-v2.1.0.html),
the open format that most scanners write, so one reader fits any of them:

```csharp
await using var stream = File.OpenRead(reportPath);
var report = await SarifReport.Read(stream, SarifReport.DefaultMaxBytes, cancellationToken);
var blocking = report.Results.Where(result => result.Level is SarifLevel.Error);
```

- Each result has the tool, the rule ID, the level, the message, and the file and first line of its first place.
- A result that names no level gets the default level of its rule, and `Warning` when the rule names none, as the
  standard says. A result whose `kind` is not `fail` has the level `None`.
- A result without a place is kept.
- A report is refused with an `InvalidDataException` that says why: it is not JSON, it has another version, it is larger
  than the limit, a run does not name its tool, or a run has no list of results. The last one means that the scan did
  not finish, so it is never read as "no findings".
- A scanner wrote the texts and the file names. Show them as data, and check a file name before it is used as a path.

### Reports

`VerificationReport.Write` prints the issues of any check in one form and returns the exit code. `RoadmapQuery.Write` answers the named
questions about the open roadmap items, such as `next-work` or `blockers-of`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Repositories`. C# namespace: `SharedKernel.Repositories`. Assembly/project identity: `SharedKernel.Repositories`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
