# PandaBear.SharedKernel.Processes

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Child process execution and executable resolution for hosts that start other programs, such as command-line tools.
Targets the repository's .NET version, has no package dependencies, and is trimming- and NativeAOT-compatible.

```csharp
using System.Diagnostics;
using SharedKernel.Processes;

IExecutableResolver resolver = PathExecutableResolver.Default;
IProcessRunner runner = new BoundedProcessRunner();

var git = resolver.Find("git") ?? throw new InvalidOperationException("git is not installed.");
var startInfo = new ProcessStartInfo(git);
startInfo.ArgumentList.Add("--version");
var output = await runner.Run(startInfo, forward: null, cancellationToken);
```

- `IProcessRunner` runs the process that a `ProcessStartInfo` describes and returns a `ProcessOutput`: the exit code and
  the collected standard output and standard error. With a `forward` writer it writes each output line there as it
  arrives and collects nothing. The file name must be a fully qualified path. Hosts and libraries take the interface, so
  tests replace it with a fake and never start a process.
- `SystemProcessRunner` runs the process as described, without a time or output limit, so it suits a long-running server
  whose standard streams stay attached to the host. Cancellation kills the whole process tree and still throws the
  cancellation. A process that cannot start, such as a missing executable, is reported as `ProcessTree.Start` reports
  it: `InvalidOperationException` (`Failed to start <file>: <reason>`) with the operating system's error inside.
- `BoundedProcessRunner` is for quick queries, such as a package manager listing: it redirects and captures both output
  streams, closes a redirected standard input, ends the process after its time limit (two minutes by default, or the
  `TimeSpan` it is created with) or above 8 Mi characters on either stream, and reports a process that leaves its output
  open after it exits. It reports a start failure as `SystemProcessRunner` does. `Capture` returns a
  `CapturedProcessOutput` with the exact standard output bytes, such as NUL-separated paths or invalid UTF-8, and the
  standard error text. It writes the given bytes to standard input and closes it, takes a byte limit for each output
  stream, and ends the process tree above a limit, after the time limit, or on cancellation, which it rethrows with the
  caller's token.
  `RunToStreams` copies stdout and stderr concurrently to separate caller-owned streams using a byte
  limit for each, without collecting the output in memory. The input overload sends bytes and closes stdin under the
  same deadline. Use `Stream.Null` for either or both destinations to discard output while still enforcing each limit.
  Transfer errors end the process tree.
  Partial output remains in the destination streams, which stay open for the caller. Each stream must
  honor asynchronous cancellation because the runner waits for writes to finish before returning.
- `GitStartInfo.Create(workingDirectory, arguments)` describes a `git` run: `git` from an absolute `PATH` directory (or
  the `IExecutableResolver` given), the arguments one by one without a shell, both output streams redirected,
  `GIT_TERMINAL_PROMPT=0`, and none of the host's forge tokens, `SSH_ASKPASS`, `SSH_ASKPASS_REQUIRE`, or `GIT_*` variables,
  `GIT_ASKPASS` and `GIT_DIR` among them. A caller adds its own `GIT_*` variables afterwards. `ApplyEnvironment(startInfo)`
  applies the same environment rules to start information that a caller built itself, such as one whose `git` a host's
  resolver chose. `GitStartInfo.Timeout` (30 seconds) is the limit that every git call of these libraries gets.
- `IExecutableResolver` finds the executable that a command name starts. `PathExecutableResolver` looks only in the
  absolute directories of `PATH`, never in the application directory, the working directory, or a relative `PATH`
  entry, so a checkout cannot supply the executable. On Unix a file needs an execute bit; on Windows `<command>.exe` is
  tried first. `PathExecutableResolver.Default` reads the process `PATH` on every call, and `Resolve` returns a fully
  qualified file name unchanged or throws when no directory contains the command.

- `ProcessTree` serves hosts that keep a child running, such as a service started for the length of a test run:
  `Start` reports a start failure as `InvalidOperationException` (`Failed to start <file>: <reason>`), and `Terminate(process,
  exitTimeout)` kills the whole tree unless it has exited and waits a bounded time, ignoring cleanup failures so the
  failure or cancellation that started the cleanup is what the caller sees.
- `ProcessEnvironment` keeps inherited values away from a child: `RemoveForgeTokens` drops every forge token variable
  (`GH_TOKEN`, `GITHUB_TOKEN`, `FORGEJO_TOKEN`, `GH_ENTERPRISE_TOKEN`, and `GITHUB_ENTERPRISE_TOKEN`, listed in
  `ForgeTokenVariableNames`), so an engine keeps tokens away
  from its children without depending on a forge library, and `IsForgeTokenVariable` tells a configuration that names
  one apart. `RemoveGitVariables` drops every `GIT_*` variable, which could point Git at another repository, index, or
  configuration, and `Remove(startInfo, names)` drops named variables. Names compare without regard to case.
  `DisableBuildServers` sets the variables of `BuildServerOptOut` (`UseSharedCompilation=false`,
  `MSBUILDDISABLENODEREUSE=1`, and `DOTNET_CLI_USE_MSBUILD_SERVER=false`) over inherited values, so a child that builds
  .NET code leaves no compiler server, MSBuild node or MSBuild server running after it exits.
- `ToolExitCodes` names the exit codes that the command-line tools share: `Success` (0), `Failed` (1) when the answer is no,
  and `NoResult` (2) when the request was refused or the result cannot be known.

The runners pass arguments one by one without a shell. They set no environment; a caller that parses a tool's output
sets the locale on the start information, as `PandaBear.SharedKernel.Packages` does.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Processes`. C# namespace: `SharedKernel.Processes`. Assembly/project identity: `SharedKernel.Processes`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
