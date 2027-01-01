using System.Diagnostics;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.CodeMetrics;

/// <summary>Applies one policy to the selected projects and all their restored frameworks.</summary>
public static class ProjectScan
{
    /// <summary>Measures each selected project and returns the highest gate exit code.</summary>
    /// <param name="inventory">The file with one repository-relative C# project path per line.</param>
    /// <param name="targets">The file with the bounds.</param>
    /// <param name="baselines">The directory with the allowed violations of the projects.</param>
    /// <param name="output">The directory that receives the reports and the violations.</param>
    /// <param name="tool">
    /// The assembly of the command that measures the projects in its arguments with <see cref="ProjectMeasurement.Run"/>. The scan starts it
    /// with <c>dotnet</c>, once for each processor.
    /// </param>
    /// <param name="error">Receives a line for each violation, or the reason of a failure.</param>
    /// <returns>0 when every bound holds, 1 for violations, or 2 for an invalid input or a project that could not be measured.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static int Run(string inventory, string targets, string baselines, string output, string tool, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            if (Contains(output, baselines) || Contains(baselines, output) || Contains(output, inventory) || Contains(output, targets))
            {
                throw new InvalidDataException("Use separate input and output locations.");
            }

            var projects = File.ReadAllLines(inventory);
            if (projects.Length == 0)
            {
                throw new InvalidDataException("Supply at least one project.");
            }

            if (Array.Find(projects, static project => Path.IsPathRooted(project) || !Contains(".", project) || !project.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                is { } invalid)
            {
                throw new InvalidDataException($"Expected a repository-relative C# project path, found '{invalid}'.");
            }

            // WHY: Loading the compiler costs more than measuring a small project, so each process measures many projects in turn.
            (string Project, string Framework)[] measured = [.. projects.Select(static project => Path.GetRelativePath(".", project))
                .SelectMany(static project => RestoredProject.Frameworks(project).Select(framework => (project, framework)))];
            foreach (var (project, framework) in measured)
            {
                var directory = Directory.CreateDirectory(Path.Combine(output, project, framework)).FullName;
                File.Delete(Path.Combine(directory, "violations.json"));
                File.Delete(Path.Combine(directory, "report.json"));
            }

            var processes = Math.Min(Environment.ProcessorCount, measured.Length);
            _ = ScanGroups.Split(measured, processes).AsParallel().WithDegreeOfParallelism(processes).Select(group => Measure(group, output, tool)).Max();
            return measured.Select(item => Check(item.Project, item.Framework, targets, baselines, output, error)).Max();
        }
        catch (Exception failure) when (failure is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException
            or InvalidDataException or KeyNotFoundException)
        {
            error.WriteLine(failure.Message);
            return 2;
        }
    }

    private static int Measure(IEnumerable<(string Project, string Framework)> measured, string output, string tool)
    {
        var start = DotnetStartInfo.CreateWithCompilerServer(".", [tool]);
        start.RedirectStandardError = false;
        start.RedirectStandardOutput = false;
        foreach (var (project, framework) in measured)
        {
            start.ArgumentList.Add(project);
            start.ArgumentList.Add(framework);
            start.ArgumentList.Add(Path.Combine(output, project, framework, "report.json"));
        }

        using var child = Process.Start(start)!;
        child.WaitForExit();
        return child.ExitCode;
    }

    private static int Check(string project, string framework, string targets, string baselines, string output, TextWriter error)
    {
        var report = Path.Combine(output, project, framework, "report.json");
        if (!File.Exists(report))
        {
            error.WriteLine($"Measurement failed for '{project}' ({framework}).");
            return 2;
        }

        var baseline = Path.Combine(baselines, project, framework + ".json");
        return MetricTargets.Check(report, targets, Path.Combine(output, project, framework, "violations.json"), File.Exists(baseline) ? baseline : null, error);
    }

    private static bool Contains(string directory, string path)
    {
        var relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
