# PandaBear.SharedKernel.DevContainers

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Development container host checks. `DevcontainerVerification` starts a repository's dev container with a pinned,
integrity-checked [Dev Container CLI](https://github.com/devcontainers/cli), runs commands inside it, and removes it.
`PodmanDnsPreflight` inspects rootless Podman aardvark-dns state without changing it. `IsolatedPodman` runs an
opt-in test command in a private local rootless Podman engine. The `dotnet repo` tool
exposes these operations as `verify-devcontainer`, `verify-podman-dns`, and `run-isolated-podman`. Its
[README](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/tools/SharedKernel.RepoConfig.Tool/README.md)
describes the checks and their output.

## Usage

```csharp
using SharedKernel.DevContainers;

var exitCode = await PodmanDnsPreflight.Run(PodmanDnsHost.Current(), quiet: false, Console.Out, Console.Error, cancellationToken);
```

- `DevcontainerHost` and `PodmanDnsHost` describe the machine: the executables, the platform, the process runner, and
  the HTTP client that downloads the pinned CLI. `Current()` describes this machine; tests pass fakes.
- `DevcontainerCliPins` pins the Node.js runtime by SHA-256 and the `@devcontainers/cli` package by its npm integrity.
  The bootstrap downloads each archive up to 256 MiB with `PinnedDownload`, and reads `bin/node` and the `package/` tree
  with `TarContent` from `PandaBear.SharedKernel.IO`: links and paths outside `package/` are rejected, and an archive
  that expands past 1 GiB or 100,000 entries is refused.
- The operations write to the writers they are given and return the exit code that the README of the tool
  documents.
- `IsolatedPodman.Run` gives a child that does not set `TESTINGPLATFORM_PIPE_DIRECTORY` a short owner-only pipe
  directory under the runtime parent or `/tmp`, so Microsoft.Testing.Platform sockets fit the Unix domain socket limit
  even under a deep `TMPDIR`, and removes it with the rest of the private workspace.
- `IsolatedPodman.Run` sets `UseSharedCompilation=false`, `MSBUILDDISABLENODEREUSE=1` and
  `DOTNET_CLI_USE_MSBUILD_SERVER=false` for the child (`ProcessEnvironment.DisableBuildServers`), over any value in the
  command's environment, so a child that builds .NET code leaves no compiler server, MSBuild node or MSBuild server for
  the quiescence check to find.
- When the child runs to its own exit, `IsolatedPodman.Run` also verifies that the private engine stays quiescent
  through teardown: it waits up to 30 seconds for owned processes to exit before it removes the private paths, then
  checks briefly that nothing recreates them. A process is owned when it inherited the private engine configuration
  or names a private engine path on its command line. It reports owned leftovers, such as a compiler server the child
  started, by process ID and name, keeps the engine files, and fails the run. The only process it signals is the
  engine's own `aardvark-dns` daemon when it outlives container teardown: SIGHUP, the reload netavark sends, when its
  configuration is empty, then SIGTERM.
- The overload with `reportTeardown` and `ownedProcessWait` tells the caller once, whatever the child's outcome, whether
  the private engine was removed (`true`) or kept (`false`), and sets the wait for owned processes; `null` keeps the
  30 seconds. A supervisor that stops the child on its own deadline uses the report to tell a clean stop from leftovers.

### Resource limits for a command

`ResourceBudgetRun.Run` starts one trusted Linux command, measures memory, scratch space and memory pressure while it runs, and stops its
process tree when a limit is passed. It writes a JSON report of what it measured. `ResourceBudgetRun.Participate` lets an isolated Podman
engine inside such a run remove itself first. `PodmanFileLogRunner` writes the output of an isolated command to bounded log files.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.DevContainers`. C# namespace: `SharedKernel.DevContainers`. Assembly/project identity: `SharedKernel.DevContainers`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.

## Scaffold images

`DevcontainerImageConfiguration.TryCreate` validates a caller-selected SHA-256 pinned image
and creates a minimal image-based Dev Container JSON configuration.
