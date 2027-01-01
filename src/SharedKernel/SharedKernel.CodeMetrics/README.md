# PandaBear.SharedKernel.CodeMetrics

Measures the coupling, cohesion, size and complexity of the types and routines in built C# projects. The
[code metrics tool](../../../tools/SharedKernel.CodeMetrics.Tool/README.md) runs it and defines each measure.

```csharp
MeasuredProject project = new("src/MyLibrary/MyLibrary.csproj", "net11.0", "metrics.json");
var status = ProjectMeasurement.Run([project], Console.Error);
```

- `ProjectMeasurement` builds trusted projects in Release with the `dotnet` SDK of the machine, runs their source generators and writes a
  JSON report for each.
- `MetricTargets` checks a report against bounds and reviewed allowances, and writes the violations.
- `ReportComparison` writes the routines that differ between two reports of a project.
- `ProjectScan` measures and checks an inventory of restored projects. It starts a command of the caller once for each processor, and that
  command passes its arguments to `ProjectMeasurement`. Projects with static web assets, and projects that reference one, share a process,
  because their builds write the same files.

Each operation returns an exit code: 0 for success, 1 for violations or a failed build, and 2 for an invalid input.
