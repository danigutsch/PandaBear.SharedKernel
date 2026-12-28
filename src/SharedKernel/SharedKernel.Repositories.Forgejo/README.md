# PandaBear.SharedKernel.Repositories.Forgejo

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The Forgejo provider of `PandaBear.SharedKernel.Repositories`: it implements the `IRepositoryLabelStore` seam, so
`RepositoryLabelSync` keeps the labels of a Forgejo repository in line with the consumer configuration. It also implements
the issue and pull request stores and the source of the closing issue check. It builds on
`PandaBear.SharedKernel.Forgejo` for the token, the API base address, and the headers, and does not reference GitHub.

```csharp
using System.Net.Http.Headers;
using SharedKernel.Forgejo;
using SharedKernel.Repositories;
using SharedKernel.Repositories.Forgejo;

using var labels = new ForgejoLabelStore(
    new SocketsHttpHandler { AllowAutoRedirect = false },
    new Uri("https://codeberg.org"),
    "owner/name",
    new ProductInfoHeaderValue("sharedkernel-repo", "1.0"),
    ForgejoToken.Find(Environment.GetEnvironmentVariable));
await RepositoryLabelSync.Run(repositoryRoot, labels, force: false, Console.Out, ct);
```

Checked on 2026-11-15 against the [API usage](https://forgejo.org/docs/latest/user/api-usage/) documentation and the
API description of Forgejo 17 (`swagger.v1.json`, [reference](https://code.forgejo.org/api/swagger)):

- `List` reads `GET /api/v1/repos/{owner}/{repo}/labels` with `limit=50` and `page` through `ForgejoPager` of
  `PandaBear.SharedKernel.Forgejo`, and fails with `InvalidOperationException` above 100 pages. Forgejo 17.0.1 answers
  the label list with `X-Total-Count` and no `Link` header, so the total is what ends the listing; without either header
  the listing reads on to the first empty page, since an instance can page by fewer than 50 labels. Forgejo returns
  colors as `rrggbb`; a leading `#` is removed in case an instance returns one.
- `Create` sends `POST /api/v1/repos/{owner}/{repo}/labels` (`CreateLabelOption`: `name`, `color` as `#rrggbb`,
  `description`) and expects 201 Created.
- `Update` sends `PATCH /api/v1/repos/{owner}/{repo}/labels/{id}` (`EditLabelOption`) and expects 200 OK. Forgejo edits
  a label by its numeric ID, so the store uses the ID that the last `List` read for the label's current name. Fields
  the configuration does not hold, such as `exclusive` and `is_archived`, are not sent and stay as they are.
- Each request times out after 30 seconds and reads at most 1 MiB. Errors report the status code and never echo a
  response body or transport message. Labels are never deleted.

## Issues and pull requests

```csharp
using var connection = new ForgejoConnection(handler, new Uri("https://codeberg.org"), "owner/name", userAgent, token);
IRepositoryIssueStore issues = new ForgejoIssueStore(connection);
IRepositoryPullRequestStore pullRequests = new ForgejoPullRequestStore(connection);
```

Tried on 2026-12-19 with Forgejo 17.0.1:

- Forgejo ignores a label that the repository does not have: the list then holds every open issue, and adding the label
  reports success. `ListOpen` leaves out issues without the label, and `AddLabel` reads the issue again and fails.
- Removing a label that the issue does not have answers 204, and one that the repository does not have 422. Both count as
  removed.
- A pull request is a draft when its title starts with `WIP:`, which `CreateDraft` adds. An instance can be configured with
  other prefixes; `CreateDraft` then closes the pull request and fails. If closing fails too, the message names the pull
  request that is still open.
- The `head` filter of the pull request list takes a branch name without an owner, so it also matches forks. `FindOpen`
  leaves those out.
- `MarkReady` takes `WIP:` or `[WIP]` from the start of the title, and fails when the pull request is still a draft
  afterwards. `ReadChecks` reads the combined commit status, which is where Forgejo Actions reports. A commit without a
  status has the state "pending" there, so the count decides, and the answer is `None`. `warning` counts as failed.
- `Merge` always sends `head_commit_id`, because Forgejo skips the comparison for an empty value. Forgejo answers 409 with
  "head out of date" when the head moved (`HeadMoved`), and 409 or 405 for a draft, a conflict, a protected branch or a
  missing right to merge (`Refused`, with the message of Forgejo as the reason). The token needs the scope
  `write:repository`.
- A page of at most 50 issues may hold 16 MiB. Above that, or with an invalid entry, `ListOpen` fails instead of leaving an
  issue out.

## Closing issues of pull requests

`ForgejoPullRequestIssueSource` implements `IPullRequestIssueSource` for `ClosingIssueVerifier`:

```csharp
using var source = new ForgejoPullRequestIssueSource(handler, new Uri("https://codeberg.org"), "owner/name", userAgent, token);
var exitCode = await ClosingIssueVerifier.Run(source, new ClosingIssueRequest("12", headCommit, LinkedLabel: null), Console.Out, Console.Error, ct);
```

- It reads `GET /api/v1/repos/{owner}/{repo}/pulls/{index}` and `GET /api/v1/repos/{owner}/{repo}/issues/{index}`. The
  issue route also answers for the number of a pull request, with a `pull_request` object in place of `null`.
- The token is sent only with requests for the repository of the source, compared exactly. Issues of other
  repositories are read anonymously.
- 401, 403, 404 and 410 for an issue mean that the forge shows none. Any other status, an answer above 512 KiB, a
  repeated JSON property, a state other than `open` or `closed`, and another number than the requested one fail.

## Access

Reading the labels of a public repository works without a token. Writing needs a token; the
[token scope](https://forgejo.org/docs/latest/user/token-scope/) documentation lists label routes under the `issue`
category.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Repositories.Forgejo`. C# namespace: `SharedKernel.Repositories.Forgejo`. Assembly/project identity: `SharedKernel.Repositories.Forgejo`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
