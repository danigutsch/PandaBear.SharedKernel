# C# code metrics

Install PandaBear.SharedKernel.CodeMetrics.Tool into the consuming repository's local .NET tool manifest from a preview package feed. Restore the manifest and target project before running locally or in CI.

```shell
dotnet tool restore
dotnet restore MyLibrary.csproj
dotnet tool run code-metrics -- MyLibrary.csproj net11.0 metrics.json
```

The tool builds the selected trusted project in Release, runs its source generators, and analyzes the source files the compiler receives. Generated source only resolves symbols. That is the output of source generators, and the project's own files for which `.editorconfig` sets `generated_code = true`, such as Entity Framework Core migrations. There is one exception: the members of `@code` blocks in `.razor` files are measured and reported at their place in that file. Markup outside `@code` is not measured. The outputs of the build stay as they are. Several projects given to one call are built by one MSBuild process without workers, which evaluates the SDK and each referenced project once and leaves no MSBuild process behind; a project that fails to build gets no report and the others are still measured. When the analyzed source has compiler errors, the tool prints them, writes no report and exits with 2. Each JSON row identifies a type, including merged partial declarations. Coupling counts distinct external type definitions resolved from simple names and named member references. The arguments of a `SuppressMessage`, `UnconditionalSuppressMessage` or `RuleExemption` attribute do not count: they name a rule and a reason for the analyzers, so constants there do not couple the type to anything. The cohesion fraction counts pairs of non-private or explicit-interface instance methods accessing a common declared field or property, including through same-type instance method calls. Zero eligible pairs produce null. Accessors and constructors are excluded as methods. Upload the output file as a CI artifact to compare runs on the same framework.

To create a local preview feed from the source checkout:

```shell
dotnet pack tools/SharedKernel.CodeMetrics.Tool -c Release -o /tmp/metrics-feed
```

From a repository with a local tool manifest, install the package using its exact generated version:

```shell
dotnet tool install PandaBear.SharedKernel.CodeMetrics.Tool --version 0.1.0-alpha.0 --source /tmp/metrics-feed
```

In GitHub Actions, after checkout, SDK setup, tool restore and project restore, invoke the composite action from a revision containing it:

```yaml
- uses: danigutsch/PandaBear.SharedKernel/.github/actions/code-metrics@<commit-sha>
  with:
    project: src/MyLibrary/MyLibrary.csproj
    framework: net11.0
    output: metrics.json
```

The same manifest command works in other CI systems.

Each type also reports its base-class depth (including System.Object) and number of directly declared interfaces. Each implemented method, constructor, destructor or operator that is not generated has a signature, project-relative file, first line, inclusive physical line span, parameter count and branch complexity. This last measure starts at one and counts explicit loops, if statements, conditional expressions, catches and filters, non-default switch labels, non-discard switch arms, guards, short-circuit boolean expressions, coalescing expressions and binary logical patterns. Nested local functions and lambdas have separate control flow and are excluded. Accessors and implicit constructors have no routine rows. These counting rules support comparing runs of this tool.

## Related analysis capabilities

- Visual Studio reports cyclomatic complexity, size, inheritance, coupling and a composite maintainability index. Its executable-line count uses logical operations. [Microsoft code metrics](https://learn.microsoft.com/en-us/visualstudio/code-quality/how-to-generate-code-metrics-data)
- SonarQube distinguishes path complexity from cognitive complexity and reports duplication, test coverage, issue-based ratings and quality gates on new or overall code. Coverage needs execution data. [Sonar metric definitions](https://docs.sonarsource.com/sonarqube-server/2025.5/user-guide/code-metrics/metrics-definition)
- Rider offers solution-wide inspections such as unused non-private members. InspectCode exports findings in SARIF with source locations and configurable severity. Public API usage by other repositories requires additional context. [Rider solution-wide analysis](https://www.jetbrains.com/help/rider/Code_Analysis__Solution-Wide_Analysis.html) and [InspectCode](https://www.jetbrains.com/help/rider/InspectCode.html)

Routine rows include cognitiveComplexity and its contributing lines and costs. The SKSTYLE020 diagnostic uses the same nesting-weighted calculation and can read the same target and allowance files. Type rows also list the instance fields and properties each method uses, including state reached through helper calls.

To compare two revisions, produce a metrics report in each checkout for the same project and framework using the same tool version. Run:

```shell
dotnet tool run code-metrics -- compare base.json head.json changes.json
```

The output lists added and removed signatures and routines with changed cognitive or branch scores. Each row gives the source location and both scores. A signature edit appears as removal and addition. A line move alone produces no change. A report whose measured types lack `fileLocal`, or that repeats a routine signature, is not a report of this tool: the command writes no output and exits with 2.

Cohesion follows directly invoked local functions. Uninvoked local functions and anonymous-function bodies are excluded from the containing method's shared-state count.

## Absolute targets

Commit a target file in the consuming repository. For example, this policy sets a maximum coupling of 20 per type, a minimum cohesion of 0.5 where cohesion is defined, and a maximum cognitive complexity of 15 per routine.

```json
{
  "coupling": { "max": 20 },
  "cohesion": { "min": 0.5 },
  "cognitiveComplexity": { "max": 15 }
}
```

```shell
dotnet tool run code-metrics -- check metrics.json targets.json violations.json
```

Each bound is inclusive. Supply both bounds for a range, or set both to the same value for an exact target. Type metrics are coupling, cohesion, methods, pairs, connected, inheritanceDepth and directInterfaces. Routine metrics are parameters, sourceLines, branchComplexity and cognitiveComplexity. A null cohesion is inapplicable and skipped.

The command writes a JSON array containing the symbol, metric, actual value and configured bounds for each violation. Exit codes are 0 for passing, 1 for violations, and 2 for invalid inputs or an I/O failure. Every measured type in the report states `fileLocal`, and a file-local type also states its `file`; a report without them is not a report of this tool, so `check` writes no output and exits with 2. In the GitHub action, set the optional targets input to the policy path. It checks every measured symbol on the current revision, including when a baseline is supplied.

File-local types (including their nested types) are compared within their project-relative source file. Moving such a type to another file appears as removal and addition. Ordinary routines retain their identity across file moves. Partial method declarations and implementations count once for cohesion. Use distinct input and output paths; the action checks all enabled outputs before measuring the project.

## Existing violations

The optional final input to `check` is a violations file from the same project and framework. For example, capture existing violations once with the four-argument command above. Commit the reviewed violations alongside the policy and use a separate output file on subsequent runs.

```shell
dotnet tool run code-metrics -- check metrics.json targets.json regressions.json baseline-violations.json
```

A new symbol must meet the configured bounds. A matching symbol outside a bound passes while its value stays equal to or improves on the committed allowance. The matching key is the metric and fully qualified symbol, plus project-relative file for file-local types and their routines. The baseline records an absolute value. Lower the allowance for an improved upper-bound metric, raise it for an improved lower-bound metric, and remove an allowance once the symbol meets the target or disappears. Review these edits alongside the source change.

A cohesion target can restrict the eligible population using `"cohesion": { "min": 0.30, "minMethods": 4, "statefulOnly": true }`. Both filters are optional. The method count is the report's eligible instance-method count. The stateful flag requires instance storage on the measured type. Roslyn includes backing fields for auto-properties, positional records and captured primary-constructor parameters. Interface properties and computed properties alone supply no storage. The cohesion calculation tracks field and property references, so reads of a captured constructor parameter can still go uncounted. With the stateful filter, a type row without `stateful` is an invalid input (exit 2).

A routine metric can exclude specific project-relative directories. For example, `"sourceLines": { "max": 60, "excludeFilePrefixes": ["Migrations/"] }` still checks other configured bounds in that directory. Use case-sensitive forward-slash paths with the trailing slash. This compares against the report's routine file, so `MigrationsReader/` stays in scope.

## Project inventories

Run a single policy against multiple restored projects from the repository root. Supply a UTF-8 text file with one repository-relative C# project path per line. Generate it from the repository's production roots or CI project selection. For example:

```shell
git ls-files 'src/**/*.csproj' 'tools/**/*.csproj' > projects.txt
dotnet tool run code-metrics -- scan projects.txt targets.json baselines TestResults/metrics
```

For each project the command reads the original target frameworks from its restored `obj/project.assets.json` and measures every framework. `src/Widgets/Widgets.csproj` on `net11.0` writes `report.json` and `violations.json` under `TestResults/metrics/src/Widgets/Widgets.csproj/net11.0/`. Its optional allowance file is `baselines/src/Widgets/Widgets.csproj/net11.0.json`. A project without an allowance receives the full absolute check. Keep inputs outside the output directory. Review each allowance change. For different policies by role, submit a project list and targets for each role.

An empty list, missing restore, or failed measurement fails the scan. Exit 1 means at least one policy violation. Exit 2 means invalid inputs or an unsuccessful measurement. The single-project command can measure projects that customize their intermediate directory.

For generic signatures containing a nullable value-type parameter, the report spells out `System.Nullable<T>`.
This distinguishes overloads taking a nullable value from overloads taking a nullable reference of the same type parameter name.
