# PandaBear.SharedKernel.Forge

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The engine of a merge train and of stacked pull requests, for a forge that has neither. It decides what one round does
to the open pull requests of a repository, does the Git work in a clone, and talks to the forge through
`IPullRequestForge`, which a provider such as
[`PandaBear.SharedKernel.Forge.Forgejo`](../SharedKernel.Forge.Forgejo/README.md) implements. The
[`forge` tool](../../../tools/SharedKernel.Forge.Tool/README.md) is its command line and describes the behaviour in
full. Targets the repository's .NET version, references only `PandaBear.SharedKernel.ConfigurationFiles` and
`PandaBear.SharedKernel.Processes`, and is trimming- and NativeAOT-compatible.

```csharp
using SharedKernel.Forge;

var policy = await TrainPolicyFile.Read(root, ct);
var train = new MergeTrain(forge, root, policy);
foreach (var line in await train.Preview(ct))
{
    Console.WriteLine(line);
}

var result = await train.Run(new TrainOptions(TimeSpan.FromHours(3), TimeSpan.FromMinutes(1), Watch: false), Console.WriteLine, ct);

var stack = new StackedPullRequests(forge, root, policy);
var landed = await stack.Land(top: 44, new TrainOptions(TimeSpan.FromHours(1), TimeSpan.FromMinutes(1), Watch: false), force: true, Console.WriteLine, ct);
```

- `TrainPolicyFile.Read` reads `<root>/.config/sharedkernel-forge.json`, the rules of the consuming repository:
  remote, trunk, candidate prefix, batch size and wait, the types that go first, the merge styles, whether a pull
  request must be up to date, and whether pull requests without a branch are accepted.
- `MergeTrain` lands the open pull requests: one merge per round at the head that was judged, behind branches as a
  candidate that one round of checks judges, or one re-sync per round by a local signed rebase. `Preview` changes
  nothing. One train runs per clone; a second `Run` reports on the running one.
- `StackedPullRequests` shows a stack, opens its pull requests, rebases its layers in one atomic leased push, and lands
  the whole stack as one candidate.
- A draft is left alone and holds what is stacked on it. A pull request whose head is in another repository is left
  alone, and so is one that was pushed without a branch unless the policy accepts them: neither needs write access to
  the repository. A pull request without a branch is updated under the topic that the forge names for it.
- `git` runs through `SharedKernel.Processes.GitStartInfo`, without the forge token, without a prompt, and with the
  hooks and the file system monitor of the clone turned off. Rebased and merged commits are signed by the
  configuration of the account, and commits that are not signed are never pushed.
- A provider reports a refused or unanswered request as `ForgeException` with the HTTP status and never the answer.
