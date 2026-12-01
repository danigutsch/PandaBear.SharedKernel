# C# code metrics

Install PandaBear.SharedKernel.CodeMetrics.Tool into the consuming repository's local .NET tool manifest from a preview package feed. Restore the manifest and target project before running locally or in CI.

    dotnet tool restore
    dotnet restore MyLibrary.csproj
    dotnet tool run code-metrics -- MyLibrary.csproj net11.0 metrics.json

The tool builds the selected trusted project in Release and analyzes its MSBuild Compile items and references. Each JSON row identifies a type, including merged partial declarations. Coupling counts distinct external type definitions resolved from simple names and named member references. The cohesion fraction counts pairs of non-private or explicit-interface instance methods accessing a common declared field or property, including through same-type instance method calls. Zero eligible pairs produce null. Accessors and constructors are excluded as methods. These source-level estimates omit source-generator output and unresolved symbols. Upload the output file as a CI artifact to compare runs on the same framework.

To create a local preview feed from the source checkout:

    dotnet pack tools/SharedKernel.CodeMetrics.Tool -c Release -o /tmp/metrics-feed

From a repository with a local tool manifest, install the package using its exact generated version:

    dotnet tool install PandaBear.SharedKernel.CodeMetrics.Tool --version 0.1.0-alpha.0 --source /tmp/metrics-feed

In GitHub Actions, after checkout, SDK setup, tool restore and project restore, invoke the composite action from a revision containing it:

    - uses: danigutsch/PandaBear.SharedKernel/.github/actions/code-metrics@<commit-sha>
      with:
        project: src/MyLibrary/MyLibrary.csproj
        framework: net11.0
        output: metrics.json

The same manifest command works in other CI systems.

Each type also reports its base-class depth (including System.Object) and number of directly declared interfaces. Each implemented method, constructor, destructor or operator has a signature, project-relative file, first line, inclusive physical line span, parameter count and branch complexity. This last measure starts at one and counts explicit loops, if statements, conditional expressions, catches and filters, non-default switch labels, non-discard switch arms, guards, short-circuit boolean expressions, coalescing expressions and binary logical patterns. Nested local functions and lambdas have separate control flow and are excluded. Accessors and implicit constructors have no routine rows. These counting rules support comparing runs of this tool.

## Related analysis capabilities

- Visual Studio reports cyclomatic complexity, size, inheritance, coupling and a composite maintainability index. Its executable-line count uses logical operations. [Microsoft code metrics](https://learn.microsoft.com/en-us/visualstudio/code-quality/how-to-generate-code-metrics-data)
- SonarQube distinguishes path complexity from cognitive complexity and reports duplication, test coverage, issue-based ratings and quality gates on new or overall code. Coverage needs execution data. [Sonar metric definitions](https://docs.sonarsource.com/sonarqube-server/2025.5/user-guide/code-metrics/metrics-definition)
- Rider offers solution-wide inspections such as unused non-private members. InspectCode exports findings in SARIF with source locations and configurable severity. Public API usage by other repositories requires additional context. [Rider solution-wide analysis](https://www.jetbrains.com/help/rider/Code_Analysis__Solution-Wide_Analysis.html) and [InspectCode](https://www.jetbrains.com/help/rider/InspectCode.html)

Routine rows include cognitiveComplexity and its contributing lines and costs. The opt-in SKSTYLE020 diagnostic uses the same nesting-weighted calculation. Type rows also list the instance fields and properties each method uses, including state reached through helper calls.

To compare two revisions, produce a metrics report in each checkout for the same project and framework using the same tool version. Run:

    dotnet tool run code-metrics -- compare base.json head.json changes.json

The output lists added and removed signatures and routines with changed cognitive or branch scores. Each row gives the source location and both scores. A signature edit appears as removal and addition. A line move alone produces no change.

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

    dotnet tool run code-metrics -- check metrics.json targets.json violations.json

Each bound is inclusive. Supply both bounds for a range, or set both to the same value for an exact target. Type metrics are coupling, cohesion, methods, pairs, connected, inheritanceDepth and directInterfaces. Routine metrics are parameters, sourceLines, branchComplexity and cognitiveComplexity. A null cohesion is inapplicable and skipped.

The command writes a JSON array containing the symbol, metric, actual value and configured bounds for each violation. Exit codes are 0 for passing, 1 for violations, and 2 for invalid inputs or an I/O failure. In the GitHub action, set the optional targets input to the policy path. It checks every measured symbol on the current revision, including when a baseline is supplied.

File-local types (including their nested types) are compared within their project-relative source file. Moving such a type to another file appears as removal and addition. Ordinary routines retain their identity across file moves. Partial method declarations and implementations count once for cohesion. Use distinct input and output paths; the action checks all enabled outputs before measuring the project.
