# Socket-free check lane

Date: 2026-11-09. Status: accepted.

In a sandbox that refuses to create Unix domain sockets, `dotnet test` (the Microsoft.Testing.Platform pipe) and project-mode
`dotnet format` (the Roslyn build host pipe) crash with `SocketException (13)`. The [sandbox tool](20261108-sandbox-tool.md) diagnoses
that. Three things still work without a socket: `dotnet format whitespace --folder`, a restore and build with node reuse off, and a built
Microsoft.Testing.Platform test executable run directly. The [CI tool README](../../tools/SharedKernel.CI.Tool/README.md#local-check)
describes the lanes, the report, and the exit rules.

## Decision

- **A new command, `dotnet ci local-check`.** It reuses selection, solution filters, the configuration, and the process abstractions of
  the CI tool, and gives the lane its own report and exit rules.
- **No new configuration.** `.config/sharedkernel-ci.json` keeps its strict schema. A test project of a slice that needs a service,
  OpenAPI targets, or Playwright browsers is not run, because only `run` provides them.
- **Selection includes the working tree.** `ProjectSelectionPlan.Write` gets an opt-in `includeWorkingTree`, because an agent has
  uncommitted work; `select` is unchanged.
- **Green must not read as complete.** Lanes are reported one by one, the report always lists what the lane does not check, and a change
  that selects nothing, a checkout that is not a Git work tree, or a `--base` that is not a commit fails. A refused socket is a failure
  that points to `dotnet sandbox doctor`, not a skip.

## Rejected alternatives

- `dotnet ci run --socket-free`. `run` reads a plan that `select` wrote for another job, builds one solution filter, starts services,
  collects coverage, and writes CI evidence around `dotnet test`; a flag would change almost every phase and make the common path harder
  to read.
- A tool of its own: it would copy selection, the process runner, and the configuration.

## Cost

- The lane does not check project-mode style and analyzer rules, coverage, or `dotnet test` itself; CI still does.
- The test executable is found through `dotnet msbuild -getProperty:TargetPath`, which assumes one target framework per test project.
- Options that only the `dotnet test` front end adds are unavailable; arguments after `--` go to the executable.

## Deferred

- Fixing whitespace in place; the report prints the command.
- A `--tfm` option for test projects with several target frameworks.
