# PandaBear.SharedKernel.Forge.Forgejo

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The Forgejo provider of [`PandaBear.SharedKernel.Forge`](../SharedKernel.Forge/README.md): `ForgejoPullRequestForge`
implements `IPullRequestForge` over the REST API of a Forgejo instance. Targets the repository's .NET version,
references `PandaBear.SharedKernel.Forge`, `PandaBear.SharedKernel.Forgejo` and `PandaBear.SharedKernel.IO`, and is
trimming- and NativeAOT-compatible.

```csharp
using System.Net.Http.Headers;
using SharedKernel.Forge.Forgejo;
using SharedKernel.Forgejo;

using var forge = new ForgejoPullRequestForge(
    new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false },
    new Uri("https://codeberg.org"),
    "owner/name",
    new ProductInfoHeaderValue("sharedkernel-forge", "1.0"),
    ForgejoToken.Find(Environment.GetEnvironmentVariable));
var open = await forge.ListOpen(ct);
```

- Every list is read to its last page.
- A merge sends `head_commit_id`, so Forgejo refuses it when the head moved, and `delete_branch_after_merge`, which is
  what moves a pull request stacked on that branch to the trunk. The styles are `merge`, `squash` and
  `fast-forward-only`; the rebase style is not offered, because Forgejo returns its commits unsigned. No override of a
  branch protection is ever sent.
- A branch brings the status checks that its protection requires, so a required check that has not reported keeps a
  pull request pending although every reported check is green.
- A pull request counts as from another repository unless Forgejo names the same repository for its head and its base.
- A pull request is a draft when Forgejo says so, which it does for a title that starts with `WIP:`. The topic of a
  pull request without a branch is the label of its head without the login of its author and the slash after it.
- Give the handler no automatic redirects, so the token never reaches another address. A refused request becomes a
  `ForgeException` that names the method, the path and the status, and never the answer of the forge.

`AgentAccounts` creates restricted accounts for coding agents and their access tokens through the administration API, and
refuses to change an account that is not such an agent. `ForgejoDestination` holds a repository with its token and creates
the `ForgejoPullRequestForge` for it; the token is in none of its texts.
