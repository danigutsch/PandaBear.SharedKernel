# PandaBear.SharedKernel.CommandLine

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The [System.CommandLine](https://learn.microsoft.com/dotnet/standard/commandline/) options that the SharedKernel
command-line tools share, so that each one validates its value the same way and reports the same messages in every tool.
References `System.CommandLine` and `PandaBear.SharedKernel.InputNormalization`, and is trimming- and NativeAOT-compatible.

```csharp
using System.CommandLine;
using SharedKernel.CommandLine;

var root = new RootOption(Environment.CurrentDirectory);
var command = new Command("verify") { root };
command.SetAction(parseResult =>
{
    var directory = root.GetExistingDirectory(parseResult);
    return 0;
});
```

- `RootOption` is `--root <path>`, the repository root. Without the option the root is the working directory that the
  constructor takes, which must be absolute. A relative value resolves against that working directory. An empty or
  white-space value is a parse error (`--root requires a directory path.`) instead of the working directory, so an
  unset shell variable cannot select it, and so is a value with a null character from a response file.
  `GetDirectory(parseResult)` returns the absolute root, which need not exist, for a command that creates it.
  `GetExistingDirectory(parseResult)` also requires an existing directory and otherwise throws a
  `DirectoryNotFoundException` whose message is `--root is not an existing directory: <path>`, with control characters
  escaped. The check runs when the command runs, not when it parses, so a documented command line with a placeholder
  root still parses.
- `DirectoryOption`, `FileOption` and `FilesOption` name a path under any option name, such as
  `new FileOption("--identity", workingDirectory)`. They follow the rules of `RootOption` for an empty value, a null
  character and a relative value; without a working directory the path stays as it was given. `FilesOption` can be given
  several times. With `AcceptsStandardInput`, a `FileOption` keeps the value `-`. The path need not exist.
- The `--repository` and `--forge` options are in
  [`PandaBear.SharedKernel.Forge`](../SharedKernel.Forge/README.md), with the other forge contracts.
- `NumberOption<TNumber>` is a number option, such as `new NumberOption<double>("--timeout", "Deadline in seconds.")`,
  that reads its value the same way on every machine: an optional sign, digits, an optional `.` decimal point and an
  optional exponent, with the invariant culture. System.CommandLine's own parser follows the machine's culture and
  accepts thousands separators, so `2,5` would be 25 everywhere and `2.5` would be 25 on a German machine. Here both a
  comma and a thousands separator are the parse error `<name> requires a number with an optional '.' decimal point and
  no thousands separator, such as 2.5.` For `double`, `Infinity` and `NaN` parse in every culture, so the command decides
  whether to refuse them.

- `SiteOption` is the required `--site <path>` of a tool that acts on a declared state: the declaration file that
  describes the site.
- `ToolUserAgent.Create` names a tool and its version in the requests that it sends, such as `sharedkernel-ci/1.2.3`.

Each option takes its help text, so a tool says what the root holds or what the repository is for. `Required` and the
rest of `Option<T>` stay available.

## Waiting for cleanup after a signal

`InvokeUntilTerminated` invokes a parsed command line in place of `ParseResult.InvokeAsync`:

```csharp
var configuration = new InvocationConfiguration { ProcessTerminationTimeout = TimeSpan.FromSeconds(20) };
return await root.Parse(args).InvokeUntilTerminated(configuration, CancellationToken.None);
```

Ctrl+C and SIGTERM cancel the token of the action, and the action gets `ProcessTerminationTimeout` to finish. Its own
exit code is returned when it does, and 130 (SIGINT) or 143 (SIGTERM) when it does not. This holds from the first
statement of the action on. System.CommandLine's own handling exits with 130 or 143 at once when the signal arrives
before the action has returned its task, which is while it runs up to its first incomplete `await`, so a command that
has started a child process or a container can exit without removing it. A `null` timeout handles no signal.

## Declared-state command groups

A tool that compares a site with its declaration and converges it offers the same verbs for each part of the site.
`DeclaredStateCommand.Add` adds them to a command group: one subcommand per `DeclaredStateVerb`, in order, each with
its own required `--site` option and the options that `extend` adds for that verb, and one action that receives the
parse result, the verb and the declaration path.

```csharp
var dhcp = new Command("dhcp", "Reconcile the DHCP scope.");
DeclaredStateCommand.Add(dhcp, "Private versioned DHCP declaration.",
    [
        new("plan", "Read the server and list what apply would change without changing it."),
        new("verify", "Fail on drift."),
        new("apply", "Converge the scope, then read it again."),
    ],
    (parseResult, verb, site, cancellationToken) => controller.Run(parseResult.InvocationConfiguration, verb, site, cancellationToken));
```
