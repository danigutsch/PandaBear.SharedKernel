using SharedKernel.CodeMetrics;

const string usage = "Usage: code-metrics PROJECT FRAMEWORK OUTPUT.json [PROJECT FRAMEWORK OUTPUT.json]...\n       code-metrics compare BASE.json HEAD.json CHANGES.json\n       code-metrics check REPORT.json TARGETS.json VIOLATIONS.json [BASELINE-VIOLATIONS.json]\n       code-metrics scan PROJECTS.txt TARGETS.json BASELINES_DIRECTORY OUTPUT_DIRECTORY";
if (args is ["--help"] or ["-h"])
{
    Console.Out.WriteLine(usage);
    return 0;
}

static bool OutputOverlaps(string outputPath, params string[] inputs)
{
    var fullPath = Path.GetFullPath(outputPath);
    var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    if (inputs.Any(input => string.Equals(Path.GetFullPath(input), fullPath, comparison)))
    {
        Console.Error.WriteLine($"Output path '{outputPath}' resolves to an input path.");
        return true;
    }

    return false;
}

if (args is ["validate-paths", var projectInput, var baselineInput, var policyInput, var reportOutput, var changesOutput, var violationsOutput])
{
    var occupied = new List<string> { projectInput };
    if (baselineInput.Length > 0)
    {
        occupied.Add(baselineInput);
    }

    if (policyInput.Length > 0)
    {
        occupied.Add(policyInput);
    }

    foreach (var destination in new[] { reportOutput, baselineInput.Length > 0 ? changesOutput : null, policyInput.Length > 0 ? violationsOutput : null })
    {
        if (destination is null)
        {
            continue;
        }

        if (OutputOverlaps(destination, [.. occupied]))
        {
            return 2;
        }

        occupied.Add(destination);
    }

    return 0;
}

if (args is ["compare", var baseline, var current, var output])
{
    return OutputOverlaps(output, baseline, current) ? 2 : ReportComparison.Write(baseline, current, output, Console.Error);
}

if (args is ["check", var report, var targets, var violations])
{
    return OutputOverlaps(violations, report, targets) ? 2 : MetricTargets.Check(report, targets, violations, baselinePath: null, Console.Error);
}

if (args is ["check", var reportPath, var policyPath, var outputPath, var allowancePath])
{
    return OutputOverlaps(outputPath, reportPath, policyPath, allowancePath) ? 2 : MetricTargets.Check(reportPath, policyPath, outputPath, allowancePath, Console.Error);
}

if (args is ["scan", var projects, var scanTargets, var baselines, var scanOutput])
{
    return ProjectScan.Run(projects, scanTargets, baselines, scanOutput, typeof(Program).Assembly.Location, Console.Error);
}

if (args.Length == 0 || args.Length % 3 != 0)
{
    Console.Error.WriteLine(usage);
    return 2;
}

MeasuredProject[] measured = [.. args.Chunk(3).Select(static item => new MeasuredProject(item[0], item[1], item[2]))];
return Array.Exists(measured, static item => OutputOverlaps(item.Report, item.Project)) ? 2 : ProjectMeasurement.Run(measured, Console.Error);
