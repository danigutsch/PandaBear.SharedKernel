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
  `GherkinVerifier`, `JsonVerifier`, `TextEncodingVerifier`, `LineEndingVerifier`, `ActionPinVerifier`,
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
- **Git:** every Git call of the package (the baseline's `git config`, the tracked-file listings of the verifiers,
  `RoadmapGitRepository`, and `TextEncodingVerifier`) starts Git from `GitStartInfo` of
  `PandaBear.SharedKernel.Processes` and runs it through `BoundedProcessRunner.Capture`: no prompt, no askpass program,
  forge token, or inherited `GIT_*` variable, at most 64 KiB of standard error and a per-command standard output limit,
  and 30 seconds per call. `TextEncodingVerifier` reads blobs through one `git cat-file --batch` session, which gets 30
  seconds for each blob.
- `GitIndexFile.List` snapshots the regular staged files matching a set of Git pathspecs. It rejects a selected symbolic link, submodule or unresolved merge. A pre-commit hook can pass its active `GIT_INDEX_FILE` explicitly, including the temporary index of a partial commit. Call `Read` with a byte limit to obtain the captured blob after concurrent changes to the index or working tree. Git reads the object locally with replacement objects disabled.
- `GitHistorySnapshot` prepares a disposable working directory for a local history scanner. Supply a trusted absolute Git executable and a complete local SHA-1 checkout. Select all fetched branches and tags, an event's commit range, or a push with a previous tip that may be missing. The snapshot verifies object connectivity and reports the revision and commit count. Keep the checkout's objects available while using the snapshot and dispose it after the scan.
- **Forge seams:** `IRepositoryLabelStore` is a repository's labels on a forge, and `RepositoryLabelSync` creates and
  updates the configured labels through it and never deletes one. `IRepositoryIssueStore` lists, reads, labels and
  comments on issues, and `IRepositoryPullRequestStore` finds the pull request of a branch and opens drafts. A provider
  package, `PandaBear.SharedKernel.Repositories.GitHub` or `PandaBear.SharedKernel.Repositories.Forgejo`, implements the
  seams for its forge. Treat the text of issues as untrusted: anyone who can open one writes it.
- **Webhooks:** `WebhookSignature.IsValid` checks the `X-Hub-Signature-256` header that GitHub and Forgejo both send
  against the raw request body. It does not detect a delivery that is sent again.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Repositories`. C# namespace: `SharedKernel.Repositories`. Assembly/project identity: `SharedKernel.Repositories`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
