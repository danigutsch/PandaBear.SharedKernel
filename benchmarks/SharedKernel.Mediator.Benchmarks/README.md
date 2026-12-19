# SharedKernel.Mediator.Benchmarks

Benchmark harness for the `SharedKernel.Mediator` discovery generator and API-shape experiments.

## Scope

- Measure discovery-report generation across the M03 scale points: 10, 100, 1,000, and 5,000 requests
- Compare clean-build, no-op rebuild, and one-handler-edit rebuild scenarios
- Capture generator allocation impact with BenchmarkDotNet's memory diagnoser
- Track generated source length for the baseline and edited inputs inside the benchmark fixture
- Report generated source count and total generated source size for discovery benchmark cases
- Compare direct `ValueTask<T>` and benchmark-only `Task<T>` handler returns
- Compare direct `Unit` command completion alongside the result-returning paths
- Cover class, record class, struct, and readonly record struct requests
- Cover synchronous and asynchronous completion paths
- Add shared benchmark-report columns for median, P95, P99, and benchmark conditions
- Compare generated-style and hand-written mediator DI service-provider build costs
- Measure handler, mediator, and first-dispatch DI costs
- Measure notification publish across sequential and parallel handler-count scale points
- Measure notification exception and cancellation publish paths
- Measure notification publish generation overhead and report generated source size
- Measure stream dispatch across direct, generated, channel-copy, buffered-copy, and manual-iterator
  strategies
- Measure analyzer throughput across clean/diagnostic-heavy inputs and analyzer option toggles
- Measure generated object-switch dispatch separately from typed and generic dispatch
- Measure direct, typed, generic-switch, static-generic-cache, dictionary, frozen-dictionary, and
  object-switch dispatch across request-count scale points
- Report BenchmarkDotNet mean, median, P95, P99, allocation, GC, conditions, and code-size metrics
  for the relevant runtime suites
- Report generated-source size for the relevant generator-focused suites
- Report synthetic generated-source size and benchmark-assembly build time for dispatch-scale cases

## Run

```powershell
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *DiscoveryBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *ApiShapeBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *DependencyInjectionBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *NotificationPublishBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *NotificationPublishFailureBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *NotificationPublishGenerationBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *PipelineDispatchBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *StreamDispatchFirstItemBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *StreamDispatchEnumerationBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *StreamDispatchCancellationBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *StreamDispatchBackpressureBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *AnalyzerPerformanceBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *ObservabilityDispatchBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *ObjectDispatchBenchmarks*
dotnet run --project benchmarks/SharedKernel.Mediator.Benchmarks/SharedKernel.Mediator.Benchmarks.csproj -c Release -- --filter *DispatchScaleBenchmarks*
```

## Notes

- The benchmark sources are synthetic and generated in-memory to isolate discovery-pipeline cost.
- `Clean build` recreates the compilation from source before running the generator.
- `No-op rebuild` reuses the same compilation and generator graph.
- `One-handler edit rebuild` reruns the graph against a compilation whose first handler body changed.
- `DiscoveryBenchmarks` covers the BM011 generator-build matrix across request counts
  `10/100/1,000/5,000`, the three rebuild scenarios, generated source count, and generated source
  size.
- `ApiShapeBenchmarks` isolates handler return-path shape only; the `Task<T>` path exists for
  benchmark comparison and is not part of the production mediator contract.
- The same suite includes a direct `Unit` command benchmark so BM001 covers the non-result
  mediator command shape as well.
- `DependencyInjectionBenchmarks` uses a generated-style benchmark mediator shell so DI build,
  resolution, and first-dispatch costs stay close to the current generated shape.
- The DI benchmark covers transient, scoped, and singleton-stateless handler lifetime candidates
  plus handler dependency counts `0`, `1`, and `5`.
- `NotificationPublishBenchmarks` covers the BM006 sequential handler-count matrix
  `0/1/3/10/50` and the parallel publish path.
- `NotificationPublishFailureBenchmarks` covers the BM006 exception and cancellation paths for both
  sequential and parallel publish strategies.
- The BM007 stream suites already cover direct stream handler, generated direct return, generated
  wrapper, channel copy, buffered copy, item-count scale points `0/1/10/1,000/100,000`, first-item
  latency, full enumeration, and the custom allocated-bytes-per-item metric.
- The same stream suite now also includes the missing manual-iterator-copy strategy and the existing
  cancellation-latency benchmark class.
- `AnalyzerPerformanceBenchmarks` covers the BM012 analyzer matrix across `NoDiagnostics` and
  `ManyDiagnostics` source modes, strict architecture rules off/on, and cancellation scan off/on.
- `ObjectDispatchBenchmarks` isolates the extra boxing and switch path for `SendObject` without
  widening the core mediator abstractions.
- The shared `BenchmarkOutputConfig` adds explicit `Median`, `P95`, `P99`, and `Conditions` columns
  so those values are present in every benchmark summary instead of depending on BenchmarkDotNet's
  heuristics.
- `DispatchScaleBenchmarks` covers class, record class, struct, and readonly record struct request
  forms.
- The dispatch scale suite varies request count across `1`, `10`, `100`, `1,000`, and `5,000`
  generated request types for each covered request shape.
- The same suite now compares candidate lookup strategies for generic dispatch:
  static generic cache, mutable dictionary, and `FrozenDictionary`.
- `PipelineDispatchBenchmarks` already covers the BM004 pipeline matrix across `0`, `1`, `3`, `5`,
  and `10` behaviors, plus delegate-chain, static-delegate-chain, generated-nested-call, and
  chain-object strategy comparisons.
- The dispatch scale suite now also varies pipeline count across `0`, `1`, `3`, and `10`, with the
  non-zero variants executing real generated-style pipeline chains around the handler call.
- `ApiShapeBenchmarks`, `ObjectDispatchBenchmarks`, `PipelineDispatchBenchmarks`, and
  `DispatchScaleBenchmarks` use `[DisassemblyDiagnoser(maxDepth: 0)]` so those suites report JIT
  code size alongside timing statistics. `maxDepth: 0` limits disassembly to the benchmark method
  itself, not its callees, keeping output focused on the dispatch entry path and preventing
  excessive output or run-time overhead from callee expansion.
- `DiscoveryBenchmarks`, `NotificationPublishGenerationBenchmarks`, and `DispatchScaleBenchmarks`
  report generated source size through benchmark-specific summary columns for the generator-focused
  slices.
- All benchmark classes keep BenchmarkDotNet's memory diagnoser enabled, so allocated bytes plus
  `Gen0`/`Gen1`/`Gen2` stay visible in every summary.

## See Also

- [SharedKernel.Mediator.SourceGenerator](../../src/SharedKernel/SharedKernel.Mediator.SourceGenerator/README.md)

## Repository analyzer regression baselines

The benchmark measures all fourteen shipped diagnostic analyzers across small
(10), medium (100) and large (500) synthetic workloads. The corpus covers ASP.NET
Core endpoint binding and service boundaries, Aspire image tags, Blazor
component injection, thin command-line tool wrappers, Domain clock usage, EF
Core unique indexes, IO buffering, Mediator dispatch, ignored Results, Style
rules, elided awaits, cognitive complexity and Testing conventions. Inputs produce diagnostics and use real compiler
references with a source fixture for the EF Core index symbols. A workload can
carry additional files, an assembly name and an output kind: the service
boundary workload supplies an in-memory `ServiceBoundaries.txt` and a
catalogued assembly name, the tool wrapper workload compiles an executable
with an entry point, and the cognitive complexity workload sets `SKSTYLE020`,
which is disabled by default, to `info`. A rule that is disabled in the
synthetic project does not run at all, so its suite would measure nothing.

[The unit tests](../../tests/SharedKernel.Mediator.Benchmarks.Tests.Unit/SharedKernel.Mediator.Benchmarks.Tests.Unit.csproj)
check the harness rather than the timings. Every shipped diagnostic analyzer
must have exactly one workload; each workload must compile without errors and
make its analyzer report more diagnostics as it grows; the committed baseline
must hold exactly the measured suites and settings. The order statistics, the
per-suite verdicts, the timing-only retry and the combination of collections
are tested with chosen values, because a wrong decision there passes or fails
the gate whatever the machine measured.

Timing starts after compilation setup. Ten warmups precede nine samples of
three fresh analyzer-driver runs with concurrent analysis disabled. Results
record median elapsed, process CPU and Roslyn execution times, allocated bytes
and a stable diagnostic count.

### Paired compiler comparison

Each workload also runs eleven paired compiler samples after two untimed warmup
compilations. Both arms create a fresh compilation from the same parsed trees,
metadata references and options, then emit the assembly to a discarded
output. The treatment arm runs the analyzer on that compilation. The first arm
alternates between pairs. A blocking garbage collection runs before each pair
and never between its two arms, so garbage from earlier work is charged to
neither arm and the alternation balances what the first arm leaves to the
second.

Every arm records elapsed time and process CPU time. The report keeps the
median of each arm for diagnosis, the median of the individual
treatment-to-control ratios for both clocks (`MedianPairedElapsedRatio` and
`MedianPairedCpuRatio`), and the minimum, maximum and interquartile range of
each set of ratios (`ElapsedRatioSpread` and `CpuRatioSpread`).

### Gate metric

The timing gate compares one paired ratio with its baseline value. That ratio
is the constant `AnalyzerRegressionGate.TimingMetric`, which the baseline file
records as `GateMetric`. A baseline collected with the other metric is
incomparable, so changing the constant needs a new collection. The gate
defaults to `PairedCpuRatio`.

- Any other process on the machine inflates wall-clock time: while the
  benchmark is descheduled its elapsed time keeps counting. Process CPU time
  counts only the time the benchmark's own threads ran.
- The ratio is paired. Each treatment run is divided by the control run beside
  it, so slow drift in machine speed affects both arms of a pair and mostly
  cancels. The median over eleven pairs ignores a few disturbed pairs.
- CPU time has limits. It is the user and kernel time of every thread of the
  process, read with `Environment.CpuUsage`, so it still includes the
  runtime's own background JIT and garbage-collection threads; that is why it
  can exceed elapsed time. Hardware contention is not removed either: a
  neighbour that evicts shared caches, saturates memory bandwidth or triggers
  frequency scaling makes the same work cost more CPU time.

### Running locally

Run on an idle machine using the pinned SDK, Release configuration and
matching tiering settings. The examples pin normal .NET tiering.

```sh
DOTNET_TieredCompilation=1 dotnet run \
  --project benchmarks/SharedKernel.Mediator.Benchmarks -c Release -- \
  --analyzer-regression collect artifacts/analyzer-baseline.json
DOTNET_TieredCompilation=1 dotnet run -c Release --no-build \
  --project benchmarks/SharedKernel.Mediator.Benchmarks -- \
  --analyzer-regression check artifacts/analyzer-baseline.json
```

Create the output directory before collecting. `collect` and `check` write
every measurement to standard output as one JSON line with a `Retry` field.

### Check and retry

`check` exits 1 for a diagnostic-count change, a gated paired ratio above 150%
of a suite's baseline value, or allocation above 120% of a suite's baseline.
Noise can push one measurement of a timing ratio over its band, so a suite
that exceeds only the timing band is measured once more in the same process
and fails only when the second measurement does not pass either. Each retried
suite prints one line to standard error with both ratios, and both
measurements appear in the JSON lines, the second with `"Retry":true`. A
diagnostic-count or allocation failure is never retried.

`check` exits 2 when the runtime, OS, architecture, configured tiering,
schema, workload settings, pair count, gate metric, limits or suite inventory
differ. The baseline records both `DOTNET_TieredCompilation` and
`COMPlus_TieredCompilation`. Analyzer failures, invalid source and zero or
unstable diagnostic counts fail collection. Allocation measurement includes
analyzer-driver scheduling and runtime work in the isolated process.

### Combining collections

One collection is one sample of a noisy quantity, so the committed baseline is
the per-field median of several independent collections:

```sh
dotnet run -c Release --no-build \
  --project benchmarks/SharedKernel.Mediator.Benchmarks -- \
  --analyzer-regression combine artifacts/analyzer-baseline.json \
  artifacts/sample-1.json artifacts/sample-2.json artifacts/sample-3.json
```

`combine` takes an odd number of collections, at least three. They must share
the settings that `check` compares, hold the same suites and report identical
diagnostic counts for every suite; otherwise it exits 2 and names the
difference. Every numeric field of a suite, allocated bytes included, becomes
the median of that field across the inputs. Suites keep the order of the first
input, and `CombinedRuns` records the number of inputs.

### Refreshing the committed baseline

Dispatch the `Analyzer performance` workflow with `mode` set to `collect` on
the branch that holds the change. Five jobs, each on a fresh hosted runner,
build the benchmark with the same steps and environment as the pull-request
check (`DOTNET_PROCESSOR_COUNT=1`, `DOTNET_TieredCompilation=1`,
`DOTNET_ROLL_FORWARD=LatestPatch`) and run `collect`. Each uploads its baseline,
its measurements and the runner and .NET logs. A final job downloads the five
samples, runs `combine` and uploads the artifact `analyzer-baseline-<attempt>`
with the combined `analyzer-baseline.json` and the five inputs. In this mode
the runner OS and runtime are recorded and are not compared with the committed
baseline, because that baseline is the one being replaced. Copy the combined
file over [the committed baseline](analyzer-baseline.json), review the
difference and commit it with the run link. Pull requests and the weekly
schedule always run `check`.

`check` rolls forward to the newest installed patch of the baseline's runtime
release (`DOTNET_ROLL_FORWARD=LatestPatch`), so the measurement runs on a
runtime with its security fixes. The gate compares the major and minor version
of the runtime and ignores the patch: the metric is a ratio measured within one
run, and the limits leave room for a servicing patch. The full runtime of every
run stays in the measurements and in `dotnet.log`. A new major or minor
runtime, or a pre-release, needs a refreshed baseline.

The baseline covers 42 suites. It is the median of five samples collected on
December 10, 2026 with SDK `11.0.101` and .NET `11.0.0` on GitHub Actions
Ubuntu `26.04.1 LTS` x64. The runners had three CPU models: two AMD EPYC
9V74, two AMD EPYC 7763 and one Intel Xeon Platinum 8370C. Across the five
samples, the paired CPU ratio of a suite varied by 7.5% at the median and 26%
at most (largest over smallest), and the paired elapsed ratio by 9.4% and 47%.
No sample was more than 1.13 times the combined median for the gated CPU
ratio, or more than 1.14 times it for allocation, which leaves room below the
1.5 and 1.2 limits. The ungated elapsed ratio reached 1.39 times.
[Baseline collection](https://github.com/danigutsch/PandaBear.SharedKernel/actions/runs/48606105411)

Refresh the versioned baseline after reviewing workload or rule changes, a
change of the gate metric or a measured intentional cost. Record the reason
and the before-and-after results in the PR. A breach that survives the retry
deserves a second workflow run before it is attributed to code. The corpus
measures representative package cost. BenchmarkDotNet mediator scenarios
provide deeper profiling of those workloads.
