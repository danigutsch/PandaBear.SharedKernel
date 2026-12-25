# PandaBear.SharedKernel.CI.Forgejo

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The Forgejo provider of `PandaBear.SharedKernel.CI`: Forgejo Actions step outputs and step summaries, the Forgejo
releases that prerelease pruning and candidate staging use, and the commit statuses that prove a tree green.
It builds on `PandaBear.SharedKernel.Forgejo` for the token, the API base address, and the headers.

```csharp
using System.Net.Http.Headers;
using SharedKernel.CI;
using SharedKernel.CI.Forgejo;
using SharedKernel.Forgejo;

using var releases = new ForgejoReleaseStore(
    new SocketsHttpHandler { AllowAutoRedirect = false },
    new Uri("https://codeberg.org"),
    "owner/name",
    new ProductInfoHeaderValue("sharedkernel-ci", "1.0"),
    ForgejoToken.Find(Environment.GetEnvironmentVariable));
await PrereleasePruner.Prune(new PrereleasePruningRequest("owner/name", 20, [], Force: false), releases, Console.Out, Console.Error, ct);
```

Checked on 2026-11-15 against the Forgejo documentation and the API description of Forgejo 17 (`swagger.v1.json`):

- `ForgejoActionsOutputs(path)` appends one `name=value` line per output to the `FORGEJO_OUTPUT` file, which the
  [Actions reference](https://forgejo.org/docs/latest/user/actions/reference/) documents for step and job outputs; every
  `FORGEJO_*` variable is also available as `GITHUB_*`. Multi-line values are refused.
- `ForgejoActionsStepSummary(path)` appends Markdown to the `FORGEJO_STEP_SUMMARY` file, which
  [Job summaries](https://forgejo.org/docs/latest/user/actions/advanced-features/) documents; Forgejo truncates a step's
  summary beyond 1 MiB.
- `ForgejoReleaseStore` lists `GET /api/v1/repos/{owner}/{repo}/releases` with `limit=50` and `page` through
  `ForgejoPager` of `PandaBear.SharedKernel.Forgejo`, which follows the `Link` header, or `X-Total-Count` without one, or
  else reads to the first empty page, and fails with `InvalidDataException` above 200 pages; it reads every page before
  anything is deleted, bounds each page to 16 MiB and each request to one minute, and deletes with
  `DELETE /api/v1/repos/{owner}/{repo}/releases/{id}` (204 No Content), which keeps the tag.
- `ForgejoReleaseAssets` reads `GET /api/v1/repos/{owner}/{repo}/releases/tags/{tag}` once per tag without credentials
  and returns the `browser_download_url` of the attachment with the requested name.
- `ForgejoCommitStatuses` reads the latest status of each context of a commit from
  `GET /api/v1/repos/{owner}/{repo}/commits/{ref}/status`, 50 a page at most, through `ForgejoPager`. Forgejo answers a commit
  without statuses with `"statuses": null`.
  `GreenTreeFinder` of the engine reads them to decide whether the job of a push can be skipped. It compares trees with Git,
  because `GET /api/v1/repos/{owner}/{repo}/git/commits/{sha}` returns the ID of the commit as `commit.tree.sha`.

Forgejo Actions documents no workflow-command annotations (`::error::` and similar), so this package offers none; the
engine emits none either.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.CI.Forgejo`. C# namespace: `SharedKernel.CI.Forgejo`. Assembly/project identity: `SharedKernel.CI.Forgejo`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
