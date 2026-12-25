using System.Diagnostics;
using System.Text.Json;

namespace SharedKernel.CodeMetrics.Tool;

/// <summary>Builds a project and repeats its compilation to obtain the compiler arguments and the source of its generators.</summary>
/// <param name="project">The absolute path of the project.</param>
/// <param name="framework">The target framework.</param>
internal sealed class ProjectBuild(string project, string framework) : IDisposable
{
    // Outputs of the repeated compilation go to a temporary directory, and its warnings were already judged by the build.
    private static readonly string[] ReplacedOptions =
        ["out:", "refout:", "pdb:", "doc:", "errorlog:", "generatedfilesout:", "touchedfiles:", "reportanalyzer", "warnaserror"];

    private readonly string _work = Directory.CreateTempSubdirectory("code-metrics").FullName;

    /// <summary>Gets the directory that relative compiler paths start from.</summary>
    public string ProjectDirectory { get; } = Path.GetDirectoryName(project)!;

    /// <summary>Gets the compiler arguments of the project.</summary>
    public IReadOnlyList<string> CompilerArguments { get; private set; } = [];

    /// <summary>Gets the source files that the project's generators add.</summary>
    public IReadOnlyList<string> GeneratedFiles { get; private set; } = [];

    /// <summary>Builds the project and runs its generators.</summary>
    /// <returns>The exit code of the step that failed, or 0.</returns>
    public int Run()
    {
        var built = Start(["msbuild", project, "-nologo", "-verbosity:quiet", "-t:Build", .. SelectedBuild]);
        if (built != 0)
        {
            return built;
        }

        // WHY: the arguments come from the design-time form of the compile target, which leaves the outputs of the build alone.
        var result = Path.Combine(_work, "arguments.json");
        var evaluated = Start(["msbuild", project, "-nologo", "-t:Compile", .. SelectedBuild, "-p:BuildProjectReferences=false",
            "-p:SkipCompilerExecution=true", "-p:ProvideCommandLineArgs=true", "-p:NonExistentFile=" + Path.Combine(_work, "missing"),
            "-getItem:CscCommandLineArgs", "-getProperty:RoslynTargetsPath", "-getResultOutputFile:" + result]);
        if (evaluated != 0)
        {
            return evaluated;
        }

        using var document = JsonDocument.Parse(File.ReadAllBytes(result));
        CompilerArguments = [.. document.RootElement.GetProperty("Items").GetProperty("CscCommandLineArgs").EnumerateArray()
            .Select(static item => item.GetProperty("Identity").GetString()!)];
        return Generate(document.RootElement.GetProperty("Properties").GetProperty("RoslynTargetsPath").GetString()!);
    }

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_work, recursive: true);

    private string[] SelectedBuild => ["-p:Configuration=Release", "-p:TargetFramework=" + framework];

    private int Generate(string compilerDirectory)
    {
        var generated = Directory.CreateDirectory(Path.Combine(_work, "generated")).FullName;
        var response = Path.Combine(_work, "compile.rsp");
        File.WriteAllLines(response,
        [
            .. CompilerArguments.Where(static argument => !IsReplaced(argument)),
            $"/out:\"{Path.Combine(_work, "measured.dll")}\"",
            $"/generatedfilesout:\"{generated}\"",
            "/skipanalyzers+",
            "/warn:0"
        ]);

        // WHY: the compiler server that the build uses keeps the generators loaded, which matters when a scan measures many projects.
        var compiled = Start([Path.Combine(compilerDirectory, "bincore", "csc.dll"), "/noconfig", "/nologo", "/shared", "@" + response]);
        GeneratedFiles = [.. Directory.EnumerateFiles(generated, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
        return compiled == 0 ? 0 : 2;
    }

    private static bool IsReplaced(string argument) =>
        argument is ['/' or '-', .. var name]
        && (name is "noconfig" || ReplacedOptions.Any(option => name.StartsWith(option, StringComparison.OrdinalIgnoreCase)));

    private int Start(IEnumerable<string> arguments)
    {
        var start = new ProcessStartInfo("dotnet", arguments) { WorkingDirectory = ProjectDirectory, RedirectStandardOutput = true };

        // WHY: The MSBuild server runs one build at a time, and the scan measures several projects at once.
        start.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"] = "false";
        using var process = Process.Start(start)!;
        Console.Error.Write(process.StandardOutput.ReadToEnd());
        process.WaitForExit();
        return process.ExitCode;
    }
}
