# PandaBear.SharedKernel.Forge

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The forge-neutral contracts that need no network, and the engine of a merge train and of stacked pull requests, for a
forge that has neither. The contracts name a forge and a repository the same way for GitHub and Forgejo; neither is a
default. The engine decides what one round does
to the open pull requests of a repository, does the Git work in a clone, and talks to the forge through
`IPullRequestForge`, which a provider such as
[`PandaBear.SharedKernel.Forge.Forgejo`](../SharedKernel.Forge.Forgejo/README.md) implements. The
[`forge` tool](../../../tools/SharedKernel.Forge.Tool/README.md) is its command line and describes the behaviour in
full. Targets the repository's .NET version, references only `System.CommandLine`,
`PandaBear.SharedKernel.ConfigurationFiles` and `PandaBear.SharedKernel.Processes`, no forge provider, and is trimming-
and NativeAOT-compatible.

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

- `ForgeKind` is the kind of a forge: `GitHub` or `Forgejo`.
- `ForgeAddress` names one forge by its kind and the HTTPS address of its web interface. `ForgeAddress.TryParse` reads
  `github`, in any case, or an address: absolute HTTPS without user information, a query, or a fragment.
  `https://github.com` is `ForgeAddress.GitHub`; `github.com` with a port or a path names nothing; any other address is
  a Forgejo instance and keeps its path. `ToString` returns a value that `TryParse` reads.
- `RepositoryName.TryParse` splits `owner/name` and refuses anything that could add a path segment or a query to a
  request address: each part holds only ASCII letters, digits, `-`, `.`, and `_`, and is neither `.` nor `..`. Every
  repository of every forge has that form. `Parse(repository, paramName)` returns the owner and the name or throws one
  `ArgumentException` for the caller's parameter. `IsValid(repository, forge)`, `IsValidOwner(owner, forge)` and
  `Parse(repository, forge, paramName)` apply the narrower rule of one forge: on GitHub an owner is at most 39 letters,
  digits, and `-`, with no `-` at either end and no `--`, and a name is at most 100 characters.
- `RepositoryOption` is the `--repository <owner/name>` option of a tool, with the form of `RepositoryName.TryParse`.
  Anything else is the parse error `--repository requires owner/name: ...`. The forge client still applies its own,
  narrower rule.
- `ForgeOption` is the `--forge <github|url>` option of a tool, with the form of `ForgeAddress.TryParse`. It has no
  default value: a command that works on more than one forge marks it `Required`, so a command line without it fails
  with `Option '--forge' is required.` A command that works on one kind passes that kind to the constructor, and a
  forge of another kind is the parse error `--forge names a GitHub forge, and this command works only on Forgejo.`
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
- `GitRemoteAddress.Read` reads the forge and the `owner/name` of a clone from the URL of a remote, and
  `GitCredential.Find` asks `git credential fill` for the token of a forge without a prompt. Both take the function that
  runs `git`; `GitQuery.Run` is the real one.
- `git` runs through `SharedKernel.Processes.GitStartInfo`, without the forge token, without a prompt, and with the
  hooks and the file system monitor of the clone turned off. Rebased and merged commits are signed by the
  configuration of the account, or with the key that the session selects through `GIT_CONFIG_COUNT`: `gpg.format` and
  `user.signingkey` are taken from it and nothing else. Commits that are not signed are never pushed.
- A provider reports a refused or unanswered request as `ForgeException` with the HTTP status and never the answer.
