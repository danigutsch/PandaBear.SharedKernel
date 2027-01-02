# PandaBear.SharedKernel.CI

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

The forge-neutral CI engine behind `dotnet ci`: it selects the test projects a change affects, runs them in
slices with their services and evidence, checks changed projects without sockets, gates changed-code coverage,
classifies and summarizes warnings, stages pinned package candidates, moves a consumer to a published candidate, prunes old prereleases, runs Stryker.NET, builds
OpenAPI documents, verifies Conventional Commit messages, and verifies the job image and action pins of workflow files. The consuming repository supplies its policy in
`.config/sharedkernel-ci.json`. The tool's
[README](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/tools/SharedKernel.CI.Tool/README.md)
describes the configuration and every command; this package applies them to any host.

## Usage

```csharp
using SharedKernel.CI;
using SharedKernel.CI.GitHub;
using SharedKernel.Processes;

var machine = new CiMachine(new SystemProcessRunner(), PathExecutableResolver.Default, TimeProvider.System);
var plan = await new TestSelector(machine).Select(
    root, Path.Combine(root, "TestResults/selection"), baseRevision,
    new GitHubActionsOutputs(Environment.GetEnvironmentVariable("GITHUB_OUTPUT")!),
    Console.Out, Console.Error, cancellationToken);
```

- `CiMachine` holds the side effects: the `IProcessRunner` and `IExecutableResolver` of
  `PandaBear.SharedKernel.Processes` that run Git, dotnet, PowerShell, and Stryker, the start of a slice's service
  process, and the `TimeProvider`. Tests pass fakes and start nothing. Every Git run gets the environment of
  `GitStartInfo.ApplyEnvironment` (no prompt, askpass program, forge token, or inherited `GIT_*` variable) and 30
  seconds; when the runner is `SystemProcessRunner`, which has no output limit, Git runs through `BoundedProcessRunner`.
- `CiServices` adds what the commands use beside processes: HTTP handlers, download limits, environment variables and the
  user agent. `CreateDefault` uses this machine, and its handlers follow no redirect by themselves.
- The operations are `TestSelector`, `SliceRunner`, `LocalCheckRunner`, `OpenApiGenerator`, `PlaywrightInstaller`,
  `CoverageVerifier`, `MutationTestRunner`, `CandidateStager`, `CandidateAdopter`, `CandidateToolInstaller`, `CandidateArchive`, `ImageInputsArchive`, `AnonymousDownload`, `PrereleasePruner`,
  `CommitMessageVerifier`, `WarningReports`, and `TestDurations`. Each takes the repository root and a settings record where it needs
  one, writes results and progress to the `TextWriter`s it is given, and throws `InvalidOperationException`,
  `InvalidDataException`, `ArgumentException`, `HttpRequestException`, or `TimeoutException` for a failure, with a
  message meant for the user.
- `WorkflowPins.Verify` reads the workflow files of a checkout and returns one line for each job image that is not the
  literal `<registry>/<name>:<tag>@sha256:<digest>` and each Forgejo action that is not pinned to a commit. It starts no
  process and sends no request. It parses the files with YamlDotNet, the only package this library depends on.
- `GitHubActionPins.Verify` reads the workflow and action files under `.github` with the same reader and returns one
  `WorkflowPinProblem` for each external action that the pin manifest does not approve at its commit and version
  comment, each local reference to a file it did not read, and each Docker action whose image is no such literal.
- `GreenTreeFinder.Find` decides whether the job of a push can be skipped, because the first parent with the same Git tree has a
  `success` for every status that matches a context. The host passes the function that reads the statuses. A Git or request
  failure does not throw: it is a decision to run the job.
- `CiConfigurationFile.Read`, `SolutionGraph.Load`, and `ProjectSelector` read the configuration and the solution and
  select projects without Git or MSBuild, for repository convention tests; there, only a project's own file makes it a
  test project. `SelectionPlanFile` reads and writes `selection.json`.
- Forge-specific parts are seams that provider packages implement: `IRunOutputs` (step outputs), `IStepSummary` (step
  summary Markdown), `IReleaseStore` (list and delete releases), and `IReleaseAssets` (public download addresses of
  release assets). `PandaBear.SharedKernel.CI.GitHub` implements them for GitHub and GitHub Actions. The engine emits
  no workflow annotations, so it defines no annotation seam.
- `KeyValueOutputFile` (an `IRunOutputs`) appends `name=value` lines to an output file, the format GitHub Actions and Forgejo
  Actions share; it refuses an empty name, a name with `=` or a line break, and a value with a line break before writing
  anything, so a value cannot add an output of its own. `MarkdownSummaryFile` (an `IStepSummary`) appends Markdown to a step
  summary file as UTF-8 without a byte order mark. The GitHub and Forgejo writers wrap them.
- The engine reads no environment variable and writes to no console. Service processes never receive a forge token (`GH_TOKEN`,
  `GITHUB_TOKEN`, `FORGEJO_TOKEN`, `GH_ENTERPRISE_TOKEN`, or `GITHUB_ENTERPRISE_TOKEN`); `PandaBear.SharedKernel.Processes`
  removes them, and a service variable cannot be named after one.

### Files of a GitHub Actions run

`GitHubWorkflowRun` reads the required variables of the run and appends to the files that `GITHUB_OUTPUT` and `GITHUB_STEP_SUMMARY` name.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.CI`. C# namespace: `SharedKernel.CI`. Assembly/project identity: `SharedKernel.CI`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
