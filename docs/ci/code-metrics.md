# Production C# quality targets

Repository quality measures new and existing symbols in production projects under `src` and `tools`. A new routine may have at most 15 cognitive complexity points, 20 branch complexity points, seven parameters and 80 physical source lines. A new type may reference at most 40 external types. Existing over-target symbols may retain their recorded values. Each additional point, parameter, line or dependency above an allowance fails the gate. The [target file](../../.config/code-metrics/targets.json) and [symbol allowances](../../.config/code-metrics/allowances) own these limits.

## Baseline and choice of thresholds

The [project inventory](code-metrics-baseline.csv) records a locked Release measurement on Linux at commit `1286e1d75169fa68f069f2df1186345e175cc8bd`, the merge of the metrics tool. All 151 shipped library projects and 12 tool projects completed on their restored framework. These include compiler extensions and testing libraries shipped to consumers. Solution tests, sample applications and benchmarks have separate purposes and fall outside these counts. There were 2,317 type rows and 7,763 measured routines. Rows count a linked source declaration in each project that compiles it.

| Metric | Starting target | Outside starting target | Enforced target | Outside enforced target at baseline |
| --- | ---: | ---: | ---: | ---: |
| Cognitive complexity | ≤15 | 110 | ≤15 | 110 |
| Branch complexity | ≤20 | 61 | ≤20 | 61 |
| Coupling | ≤30 | 234 | ≤40 | 110 |
| Parameters | ≤7 | 78 | ≤7 | 78 |
| Physical routine lines | ≤60 | 198 | ≤80 | 80 |
| Cohesion, stateful types with ≥4 eligible methods | ≥0.30 | 23 | Review | |

The complexity limits catch unusual control flow even in tool engines. Seven parameters admits over 98% of measured signatures and keeps dependency or contract growth visible. Outgoing coupling includes framework types and APIs reached through member calls. Compiler extensions walk Roslyn's symbol and syntax hierarchies, and command-line engines coordinate processes, Git and filesystem APIs. Forty is the 95th percentile across types. Length counts the entire declaration including attributes, signatures, comments and multiline data. Eighty is close to the 99th percentile of 81 lines. Review dependencies above 30 and routines beyond 60 lines while reading the change, even when CI passes.

| Project role | Projects | Types | Routines | Eligible stateful types | Cognitive >15 | Branch >20 | Coupling >30 | Parameters >7 | Lines >60 | Cohesion <0.30 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Runtime | 91 | 1268 | 3455 | 62 | 35 | 10 | 81 | 24 | 55 | 11 |
| Roslyn | 23 | 174 | 921 | 2 | 7 | 10 | 41 | 2 | 41 | 0 |
| Tool engines | 17 | 602 | 2080 | 16 | 57 | 37 | 84 | 47 | 79 | 2 |
| Test support | 20 | 197 | 907 | 31 | 2 | 1 | 7 | 1 | 3 | 9 |
| CLI | 12 | 76 | 400 | 2 | 9 | 3 | 21 | 4 | 20 | 1 |

Tool engines include repository and CI automation, versioning, documentation, package inspection, sandbox and development tooling. Roslyn projects are the analyzers, generators and code fixes targeting .NET Standard. Test support includes the consumer testing and integration-testing libraries. CLI projects are packaged executables under `tools`. Runtime covers the remaining libraries. The CSV gives each project's role, framework, population, maxima, minimum eligible cohesion and counts outside the six starting targets. Blank extrema indicate an empty population.

## Advisory measurements and coverage

The cohesion score is the fraction of eligible instance-method pairs sharing a declared field or property, including state reached through same-type helper calls. For this review a stateful type declares instance storage, including a compiler-generated backing field. An interface or computed property alone contributes no storage. The storage marker was checked with the policy-aware tool on the same project inventory. Eligibility requires four non-private or explicit-interface instance methods. 113 types qualified and 23 fell below 0.30. A lower score can reflect unrelated responsibilities, disjoint value properties or separate operations on a single abstraction. The tool counts the fields and properties declared by the type that it can resolve from each method. Captured primary-constructor parameters, inherited or external state, and state used only by anonymous callbacks can leave real connections uncounted. For example, `S3ObjectResponseStream` forwards reads and seeks to the S3 response captured by its primary constructor. Nine eligible methods yield zero measured cohesion. Read the reported methods and their state sets before proposing a split. Inheritance depth, interface count and method count supply context for these reviews.

Four projects produced type rows and zero routine bodies (AuditTrail, MalwareScanning, Mediator.Abstractions and Testing.EntityFrameworkCore). Top-level statements, primary constructors (including positional records), property accessors and implicit constructors have no routine rows. A lambda or local function has no independent routine row. In particular, the top-level measurement implementation in the metrics CLI needs direct code review. Enums and delegates have no type rows. Source-generator output and Razor-generated component logic are outside this source analysis. Unresolved symbols can understate coupling and cohesion. Check the original source for dependencies in these constructs. The [tool README](../../tools/SharedKernel.CodeMetrics.Tool/README.md) defines the measures.

## Reproduce the gate

After the locked restore and Release build described in [Development and quality](../development.md), run from the repository root:

```sh
git ls-files 'src/**/*.csproj' 'tools/**/*.csproj' > /tmp/metrics-projects.txt
dotnet run --project tools/SharedKernel.CodeMetrics.Tool -c Release --no-build --no-restore -- scan /tmp/metrics-projects.txt .config/code-metrics/targets.json .config/code-metrics/allowances TestResults/code-metrics
```

Full validation measures every production project. On scoped pull requests, the existing CI selection plan supplies affected production projects, including dependents. The quality job builds that selection before measuring it. The `production-code-metrics` artifact contains a report and violations for each measured project and framework. A failed measurement fails repository quality.

Library maintainers own the existing allowances. Each entry identifies a metric, symbol and accepted value within its project and framework. The initial measurement identified 439 over-target metric values in 80 projects. Three tool allowances became unnecessary when policy parsing changed and `ReportComparison.Write` fell from 30 cognitive and 22 branch points to 9 each. The committed inventory retains 436 allowances across 79 projects. The allowances preserve compatibility for existing call signatures and let maintainers change high-complexity code with focused regression tests. Review and remove or tighten allowances as their symbols improve. Review remaining allowances by 2027-03-01 and whenever the SDK or measurement rules change. A new or enlarged allowance requires a reason tied to the symbol and measurements in the PR. To inspect debt before applying allowances, run the tool's `check` command with only the report, targets and a fresh violations path.

## Reviewed code

- `PageWindow.ParsePage` already met the routine and coupling targets. Its hand-written accumulation duplicated overflow handling provided by invariant `int.TryParse`. Retaining the ASCII-digit guard preserves malformed input handling and saturation. The routine moved from 20 to 9 lines, cognitive complexity from 4 to 2 and branches from 5 to 4. Referencing globalization APIs moved type coupling from 7 to 9. The paging suite exercises leading zeroes, overflow followed by an invalid character, embedded NUL and non-ASCII digits.
- `ChangedLines.Parse` has 56 cognitive and 46 branch points. Its hunk counters and file-header state protect changed-line coverage evidence. Separating hunk accounting from header recognition warrants tests for incomplete and malformed patches. `SliceRun.Run` spans 308 lines and manages build, service and test lifetimes.
- `TestingCodeFixProvider` references 149 distinct types. Its fix registrations span several diagnostic families. `Iban.GetPattern` has 90 branch points from country alternatives. Review changes there against the country-specific patterns. `SecretRuleCatalog.Build` occupies 350 lines of rule definitions; catalog organization and detector behavior matter more than shortening declarations.
