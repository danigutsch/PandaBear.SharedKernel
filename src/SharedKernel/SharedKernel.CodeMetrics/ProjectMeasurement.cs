using System.Text.Json.Nodes;
using Microsoft.CodeAnalysis;

namespace SharedKernel.CodeMetrics;

/// <summary>Builds projects and writes a report with the metrics of each.</summary>
public static class ProjectMeasurement
{
    private const int ListedErrors = 20;

    /// <summary>Builds the projects in one MSBuild process and measures them in turn. A project that fails gets no report.</summary>
    /// <param name="projects">The projects.</param>
    /// <param name="error">Receives what the builds print and the reason of a failure.</param>
    /// <returns>The highest result of a project: 0 for a report, 1 for a failed build, or 2 for source that cannot be measured.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static int Run(IReadOnlyCollection<MeasuredProject> projects, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(projects);
        ArgumentNullException.ThrowIfNull(error);

        // WHY: Loading the compiler costs more than measuring a small project, so a scan gives one process many projects.
        using var builds = new BuildBatch([.. projects.Select(static item => (Path.GetFullPath(item.Project), item.Framework))], error);
        return projects.Select(item => Measure(builds, item, error)).Max();
    }

    private static int Measure(BuildBatch builds, MeasuredProject project, TextWriter error)
    {
        var build = builds.For(Path.GetFullPath(project.Project), project.Framework, error);
        var status = build.Run();
        if (status != 0)
        {
            return status;
        }

        var source = new MeasuredSource(build);
        var errors = source.Errors();
        if (errors.Length > 0)
        {
            // WHY: An unresolved symbol would lower the numbers without a trace.
            error.WriteLine($"The measured source of '{project.Project}' has {errors.Length} compiler errors:");
            foreach (var diagnostic in errors.Take(ListedErrors))
            {
                error.WriteLine(diagnostic);
            }

            return 2;
        }

        var types = source.Types()
            .GroupBy(node => (INamedTypeSymbol)source.Compilation.GetSemanticModel(node.SyntaxTree).GetDeclaredSymbol(node)!, SymbolEqualityComparer.Default)
            .OrderBy(static group => group.Key!.ToDisplayString(), StringComparer.Ordinal)
            .Select(group => (JsonNode)new TypeMeasurement(source, (INamedTypeSymbol)group.Key!, [.. group]).ToJson());
        File.WriteAllText(project.Report, new JsonArray([.. types]).ToJsonString());
        return 0;
    }
}
