# PandaBear.SharedKernel.Repositories.GitHub

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

GitHub provider for `PandaBear.SharedKernel.Repositories`. It synchronizes repository labels, reads and labels issues, opens draft pull requests, projects roadmap items
to GitHub issues and Projects, reconciles and imports issues, runs the integrity-bound roadmap automation steps, links
sub-issues, writes and submits dependency snapshots, and checks commit signing keys. Authenticated operations use a `GitHubConnection`, which
uses the GitHub REST headers of `PandaBear.SharedKernel.GitHub`.

## Usage

```csharp
using SharedKernel.GitHub;
using SharedKernel.Repositories;
using SharedKernel.Repositories.GitHub;

using var connection = new GitHubConnection(
    new HttpClientHandler { AllowAutoRedirect = false },
    new ProductInfoHeaderValue("my-tool", "1.0"),
    GitHubToken.Find(Environment.GetEnvironmentVariable),
    "Set GH_TOKEN or GITHUB_TOKEN before syncing labels.");
var store = new GitHubLabelStore("owner/repository", connection);
await RepositoryLabelSync.Run(rootPath, store, force: false, Console.Out, cancellationToken);
```

- `GitHubConnection` borrows an `HttpClient` the caller configured, or creates one from an injected
  `HttpMessageHandler` and token the first time an operation sends a request, so validation errors come before a
  missing-token error. The caller disposes it.
- `GitHubLabelStore` implements `IRepositoryLabelStore` over the
  [REST labels API](https://docs.github.com/rest/issues/labels).
- `GitHubSettingsSync` sets the merge settings of a repository and the ruleset `default` of its default branch from the `branchProtection` section of the
  consumer configuration, over the [repository](https://docs.github.com/rest/repos/repos) and [ruleset](https://docs.github.com/rest/repos/rules) APIs.
  It keeps the rules and bypass actors that the configuration does not name.
- `GitHubIssueStore` implements `IRepositoryIssueStore` and `GitHubPullRequestStore` implements
  `IRepositoryPullRequestStore`, over the [issues](https://docs.github.com/en/rest/issues/issues) and
  [pulls](https://docs.github.com/en/rest/pulls/pulls) APIs. Keep one issue store for each repository that you poll: it sends
  the entity tag of its last answer, and an
  [unchanged answer does not count](https://docs.github.com/en/rest/using-the-rest-api/best-practices-for-using-the-rest-api#use-conditional-requests)
  against the rate limit of an authenticated account. GitHub offers drafts in private repositories only on paid plans, and
  otherwise `CreateDraft` fails.
- `MarkReady` uses the GraphQL mutation `markPullRequestReadyForReview`, because the REST API cannot end a draft. `ReadChecks`
  counts check runs and commit statuses together: a skipped or neutral check run says nothing, and a commit with nothing that
  passed has the state `None`. `Merge` sends the expected commit as `sha`; GitHub answers 409 when the head moved and 405
  when it does not merge. A token needs Checks: read and Commit statuses: read to read checks, and Contents: write to merge.
  GitHub does not document the permission of the mutation; Pull requests: write is the one for changing a pull request. Without access GitHub answers 404, which is reported as a failure.
- `GitHubRoadmapSyncer`, `GitHubRoadmapReconciler`, and `GitHubRoadmapIntake` preview or apply roadmap projection,
  reconciliation, and import. `RoadmapAutomationService` runs the plan, validate, apply, seal, verify, and publish
  steps of the roadmap maintenance workflow, and `RoadmapAutomationPlan` and `RoadmapAutomationResultSeal` are the
  reviewed artifacts it reads and writes.
- `GitHubSubissueLinker` links an issue to a parent through the
  [sub-issues API](https://docs.github.com/rest/issues/sub-issues).
- `GitHubEnvironmentProtectionVerifier.Verify` reads the exact deployment environment using a caller-owned GitHub
  client that refuses redirects. It requires an explicit disabled administrator-bypass setting and a configured user
  or team reviewer. Public metadata can be read anonymously. See the
  [environment API](https://docs.github.com/en/rest/deployments/environments#get-an-environment).
- `GitHubSigningKeyVerifier.Run` checks that an account lists an SSH key as a signing key. The list is public, so give it
  a client without a token. GitHub shows a commit as verified only when its committer address is also a verified address of
  the account, which the check does not see.
- `GitHubWebFlowKey.Import` checks the full fingerprints of the keys that GitHub signs website commits with, imports them
  into the GPG keyring of the user when `apply` is set, and only names the command that certifies the current key
  (`GitHubWebFlowKey.Fingerprint`). A file with a key that is not pinned, or without the current one, is refused. A run without
  `apply` still starts `gpg` to read the file and the keyring. No `gpg` of a checkout around the current directory or the file starts.
- `GitHubDependencySnapshot.TryWrite` writes a
  [dependency submission](https://docs.github.com/rest/dependency-graph/dependency-submission) snapshot from the
  committed NuGet lock files of a reviewed commit, and `GitHubDependencySubmission.Run` submits it.
- `GitHubRoadmapReconcileIssue`, `GitHubRoadmapReconcileRelation`, and `GitHubIssueSnapshotDigest` are the issue
  snapshot that the reconciliation manifest records, with its digest.

### Connections from the environment

`GitHubConnections` creates a connection with the token in `GH_TOKEN` or `GITHUB_TOKEN`, and clients for reads that need no token. Their
handlers refuse redirects, so a token never reaches another host.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Repositories.GitHub`. C# namespace: `SharedKernel.Repositories.GitHub`. Assembly/project identity: `SharedKernel.Repositories.GitHub`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
