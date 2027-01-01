using System.Diagnostics;
using System.Text.Json;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.CodeMetrics.Tool;

/// <summary>Applies one policy to the selected projects and all their restored frameworks.</summary>
internal static class ProjectScan
{
    /// <summary>Measures each selected project and returns the highest gate exit code.</summary>
    public static int Run(string inventory, string targets, string baselines, string output)
    {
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
            // The projects write below their own directories, so the processes do not wait for each other.
            (string Project, string Framework)[] measured = [.. projects.Select(static project => Path.GetRelativePath(".", project))
                .SelectMany(static project => Frameworks(project).Select(framework => (project, framework)))];
            foreach (var (project, framework) in measured)
            {
                var directory = Directory.CreateDirectory(Path.Combine(output, project, framework)).FullName;
                File.Delete(Path.Combine(directory, "violations.json"));
                File.Delete(Path.Combine(directory, "report.json"));
            }

            var processes = Math.Min(Environment.ProcessorCount, measured.Length);
            _ = measured.Select(static (item, index) => (item, index)).GroupBy(entry => entry.index % processes, static entry => entry.item)
                .AsParallel().WithDegreeOfParallelism(processes).Select(group => Measure(group, output)).Max();
            return measured.Select(item => Check(item.Project, item.Framework, targets, baselines, output)).Max();
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException
            or InvalidDataException or KeyNotFoundException)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    private static string[] Frameworks(string project)
    {
        var assets = Path.Combine(Path.GetDirectoryName(project)!, "obj", "project.assets.json");
        using var restored = JsonDocument.Parse(BoundedReader.ReadAllBytes(assets, BoundedReader.ReportFileLimit));
        string?[] frameworks = [.. restored.RootElement.GetProperty("project").GetProperty("restore").GetProperty("originalTargetFrameworks")
            .EnumerateArray().Select(static item => item.GetString())];
        if (frameworks.Length == 0)
        {
            throw new InvalidDataException($"No restored frameworks for '{project}'.");
        }

        if (Array.Exists(frameworks, static framework => string.IsNullOrWhiteSpace(framework) || framework is "." or ".." || framework != Path.GetFileName(framework)))
        {
            throw new InvalidDataException($"Invalid restored framework for '{project}'.");
        }

        return frameworks!;
    }

    private static int Measure(IEnumerable<(string Project, string Framework)> measured, string output)
    {
        var start = DotnetStartInfo.CreateWithCompilerServer(".", [typeof(ProjectScan).Assembly.Location]);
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

    private static int Check(string project, string framework, string targets, string baselines, string output)
    {
        var report = Path.Combine(output, project, framework, "report.json");
        if (!File.Exists(report))
        {
            Console.Error.WriteLine($"Measurement failed for '{project}' ({framework}).");
            return 2;
        }

        var baseline = Path.Combine(baselines, project, framework + ".json");
        return MetricTargets.Check(report, targets, Path.Combine(output, project, framework, "violations.json"), File.Exists(baseline) ? baseline : null);
    }

    private static bool Contains(string directory, string path)
    {
        var relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
