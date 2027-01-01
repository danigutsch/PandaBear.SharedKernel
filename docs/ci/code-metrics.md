# Production C# quality targets

Repository quality measures new and existing symbols in production projects under `src` and `tools`. A new routine may have at most 15 cognitive complexity points, 20 branch complexity points, seven parameters and 80 physical source lines. A new type may reference at most 40 external types. Existing over-target symbols may retain their recorded values. Each additional point, parameter, line or dependency above an allowance fails the gate. The [target file](../../.config/code-metrics/targets.json) and [symbol allowances](../../.config/code-metrics/allowances) own these limits. `SKSTYLE020` reads the same files during the build, so a routine above its cognitive complexity limit also fails to compile, in test, sample and benchmark projects too.

## Choice of thresholds

| Metric | Enforced target | Review target |
| --- | ---: | ---: |
| Cognitive complexity | ≤15 | ≤15 |
| Branch complexity | ≤20 | ≤20 |
| Coupling | ≤40 | ≤30 |
| Parameters | ≤7 | ≤7 |
| Physical routine lines | ≤80 | ≤60 |
| Cohesion, stateful types with ≥4 eligible methods | Advisory | ≥0.30 |

The complexity limits catch unusual control flow even in tool engines. Seven parameters admits nearly every signature and keeps dependency or contract growth visible. Outgoing coupling includes framework types and APIs reached through member calls. Compiler extensions walk Roslyn's symbol and syntax hierarchies, and command-line engines coordinate processes, Git and filesystem APIs, so the coupling limit of 40 sits near the 95th percentile of types. Length counts the entire declaration including attributes, signatures, comments and multiline data, and 80 lines sits near the 99th percentile of routines. Review dependencies above 30 and routines beyond 60 lines while reading the change, even when CI passes.

The measurement covers the shipped library and tool projects, including compiler extensions and testing libraries shipped to consumers. Solution tests, sample applications and benchmarks have separate purposes and fall outside it. Rows count a linked source declaration in each project that compiles it.

## Advisory measurements and coverage

The cohesion score is the fraction of eligible instance-method pairs sharing a declared field or property, including state reached through same-type helper calls. A stateful type declares instance storage, including a compiler-generated backing field. An interface or computed property alone contributes no storage. Eligibility requires four non-private or explicit-interface instance methods. A lower score can reflect unrelated responsibilities, disjoint value properties or separate operations on a single abstraction. The tool counts the fields and properties declared by the type that it can resolve from each method. Captured primary-constructor parameters, inherited or external state, and state used only by anonymous callbacks can leave real connections uncounted. For example, a stream that forwards reads and seeks to a response captured by its primary constructor measures zero cohesion. Read the reported methods and their state sets before proposing a split. Inheritance depth, interface count and method count supply context for these reviews.

A project can produce type rows and no routine rows. Top-level statements, primary constructors (including positional records), property accessors and implicit constructors have no routine rows. A lambda or local function has no independent routine row, so top-level programs need direct code review. Enums and delegates have no type rows. Code written in `.razor` files is measured at its place in that file: the members of `@code` blocks count like the members of any other class. Markup outside `@code` is not measured, so neither its control flow nor the components and types it uses appear in the numbers. Other source-generator output resolves symbols and is not measured. A measurement fails when the source has compiler errors, because unresolved symbols would understate coupling and cohesion. The [tool README](../../tools/SharedKernel.CodeMetrics.Tool/README.md) defines the measures.

## Reproduce the gate

After the locked restore and Release build described in [Development and quality](../development.md), run from the repository root:

```sh
git ls-files 'src/**/*.csproj' 'tools/**/*.csproj' > /tmp/metrics-projects.txt
dotnet run --project tools/SharedKernel.CodeMetrics.Tool -c Release --no-build --no-restore -- scan /tmp/metrics-projects.txt .config/code-metrics/targets.json .config/code-metrics/allowances TestResults/code-metrics
```

Full validation measures every production project. On scoped pull requests, the CI selection plan supplies affected production projects, including dependents. The build job of the validation workflow builds that selection before measuring it. The `production-code-metrics` artifact contains a report and violations for each measured project and framework. A failed measurement fails the build job.

Library maintainers own the allowances. Each entry identifies a metric, symbol and accepted value within its project and framework. The allowances preserve compatibility for existing call signatures and let maintainers change high-complexity code with focused regression tests. Review and remove or tighten allowances as their symbols improve. Review remaining allowances by 2027-03-01 and whenever the SDK or measurement rules change. A new or enlarged allowance requires a reason tied to the symbol and measurements in the change. To inspect debt before applying allowances, run the tool's `check` command with only the report, targets and a fresh violations path.
