using System.Diagnostics;
using System.Text.Json;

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

            // WHY: A project is measured by processes of its own and writes below its own directory, so projects do not wait for each other.
            return projects.AsParallel().WithDegreeOfParallelism(Environment.ProcessorCount)
                .Select(project => CheckProjectOrReport(Path.GetRelativePath(".", project), targets, baselines, output))
                .Aggregate(0, Math.Max);
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException
            or InvalidDataException or KeyNotFoundException)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    private static int CheckProjectOrReport(string project, string targets, string baselines, string output)
    {
        try
        {
            return CheckProject(project, targets, baselines, output);
        }
        catch (Exception error) when (error is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException
            or InvalidDataException or KeyNotFoundException)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    private static int CheckProject(string project, string targets, string baselines, string output)
    {
        int status = 0;
        var assets = Path.Combine(Path.GetDirectoryName(project)!, "obj", "project.assets.json");
        using var restored = JsonDocument.Parse(File.ReadAllBytes(assets));
        var frameworks = restored.RootElement.GetProperty("project").GetProperty("restore").GetProperty("originalTargetFrameworks");
        if (frameworks.GetArrayLength() == 0)
        {
            throw new InvalidDataException($"No restored frameworks for '{project}'.");
        }

        foreach (var item in frameworks.EnumerateArray())
        {
            var framework = item.GetString();
            if (string.IsNullOrWhiteSpace(framework) || framework is "." or ".." || framework != Path.GetFileName(framework))
            {
                throw new InvalidDataException($"Invalid restored framework for '{project}'.");
            }

            status = Math.Max(status, CheckFramework(project, framework, targets, baselines, output));
        }

        return status;
    }

    private static int CheckFramework(string project, string framework, string targets, string baselines, string output)
    {
        var directory = Directory.CreateDirectory(Path.Combine(output, project, framework)).FullName;
        var report = Path.Combine(directory, "report.json");
        var violations = Path.Combine(directory, "violations.json");
        File.Delete(violations);
        File.Delete(report);
        // WHY: Each project releases its Roslyn compilation and metadata when measurement exits.
        var start = new ProcessStartInfo("dotnet")
        {
            ArgumentList = { typeof(ProjectScan).Assembly.Location, project, framework, report }
        };
        using var child = Process.Start(start)!;
        child.WaitForExit();
        if (child.ExitCode != 0)
        {
            Console.Error.WriteLine($"Measurement failed for '{project}' ({framework}).");
            return 2;
        }

        var baseline = Path.Combine(baselines, project, framework + ".json");
        return MetricTargets.Check(report, targets, violations, File.Exists(baseline) ? baseline : null);
    }

    private static bool Contains(string directory, string path)
    {
        var relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
