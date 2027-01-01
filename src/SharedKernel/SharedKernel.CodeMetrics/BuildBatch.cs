using System.Xml.Linq;

namespace SharedKernel.CodeMetrics;

/// <summary>Builds the measured projects in one MSBuild process and records the compiler arguments of each.</summary>
internal sealed class BuildBatch : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("code-metrics").FullName;
    private readonly Dictionary<(string Project, string Framework), string[]> _recorded;
    private int _builds;

    /// <summary>Builds each project for its framework. A project whose build fails gets no compiler arguments.</summary>
    /// <param name="measured">The absolute path and the target framework of each project.</param>
    /// <param name="error">Receives what MSBuild and the compiler print.</param>
    public BuildBatch(IReadOnlyCollection<(string Project, string Framework)> measured, TextWriter error)
    {
        // WHY: One process evaluates the SDK and each referenced project once. A process for each project spent most of a scan on that.
        var capture = Path.Combine(_work, "capture.targets");
        new XElement("Project",
            new XElement("Target", new XAttribute("Name", "CodeMetricsArguments"), new XAttribute("AfterTargets", "CoreCompile"),
                new XElement("WriteLinesToFile",
                    new XAttribute("File", "$(CodeMetricsDirectory)$([System.Guid]::NewGuid()).rsp"),
                    new XAttribute("Lines", "$(MSBuildProjectFullPath);$(TargetFramework);$(RoslynTargetsPath);@(CscCommandLineArgs)"),
                    new XAttribute("Overwrite", "true")))).Save(capture);

        // WHY: the arguments come from the design-time form of the compile target, which leaves the outputs of the build alone.
        // No property names the project, because a referenced project is evaluated again for each set of properties that reaches it.
        var design = "BuildProjectReferences=false;SkipCompilerExecution=true;ProvideCommandLineArgs=true;NonExistentFile=" + Escape(Path.Combine(_work, "missing"))
            + ";CustomAfterMicrosoftCommonTargets=" + Escape(capture) + ";CodeMetricsDirectory=" + Escape(_work + Path.DirectorySeparatorChar);
        var target = new XElement("Target", new XAttribute("Name", "Measure"));
        var index = 0;
        foreach (var (project, framework) in measured)
        {
            var selected = "Configuration=Release;TargetFramework=" + Escape(framework);
            var built = "Built" + index++;
            target.Add(
                new XElement("MSBuild", new XAttribute("Projects", Escape(project)), new XAttribute("Targets", "Build"), new XAttribute("Properties", selected),
                    new XAttribute("ContinueOnError", "ErrorAndContinue"),
                    new XElement("Output", new XAttribute("TaskParameter", "TargetOutputs"), new XAttribute("ItemName", built))),
                new XElement("MSBuild", new XAttribute("Condition", "'@(" + built + ")' != ''"), new XAttribute("Projects", Escape(project)),
                    new XAttribute("Targets", "Compile"), new XAttribute("Properties", selected + ";" + design), new XAttribute("ContinueOnError", "ErrorAndContinue")));
        }

        var all = Path.Combine(_work, "measured.proj");
        new XElement("Project", target).Save(all);

        // WHY: a scan runs one of these builds for each processor, so workers of their own would multiply the processes.
        _ = ProjectBuild.Start(_work, ["msbuild", all, "-nologo", "-verbosity:quiet", "-maxCpuCount:1", "-t:Measure"], error);
        _recorded = Directory.EnumerateFiles(_work, "*.rsp").Select(File.ReadAllLines).ToDictionary(static lines => (lines[0], lines[1]));
    }

    /// <summary>Gets the build of one of the projects.</summary>
    /// <param name="project">The absolute path of the project.</param>
    /// <param name="framework">The target framework.</param>
    /// <param name="error">Receives what the compiler prints.</param>
    /// <returns>The build, which fails when the project was not built.</returns>
    public ProjectBuild For(string project, string framework, TextWriter error) =>
        new(project, _recorded.GetValueOrDefault((project, framework)), Directory.CreateDirectory(Path.Combine(_work, "build" + _builds++)).FullName, error);

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_work, recursive: true);

    // MSBuild reads these characters in a project path or a property value as its own syntax.
    private static string Escape(string value) =>
        value.Replace("%", "%25", StringComparison.Ordinal).Replace(";", "%3B", StringComparison.Ordinal)
            .Replace("$", "%24", StringComparison.Ordinal).Replace("@", "%40", StringComparison.Ordinal);
}
