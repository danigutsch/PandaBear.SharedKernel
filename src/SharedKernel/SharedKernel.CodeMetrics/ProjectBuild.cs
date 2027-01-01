using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.CodeMetrics;

/// <summary>Repeats the compilation of a built project to obtain the compiler arguments and the source of its generators.</summary>
/// <param name="project">The absolute path of the project.</param>
/// <param name="recorded">
/// The lines that the build wrote: the project, the framework, the directory of the compiler, then the compiler arguments. Null when the
/// build of the project failed.
/// </param>
/// <param name="work">An empty directory for the outputs of the repeated compilation.</param>
/// <param name="error">Receives what the compiler prints.</param>
internal sealed class ProjectBuild(string project, string[]? recorded, string work, TextWriter error)
{
    // Outputs of the repeated compilation go to a temporary directory, and its warnings were already judged by the build.
    private static readonly string[] ReplacedOptions =
        ["out:", "refout:", "pdb:", "doc:", "errorlog:", "generatedfilesout:", "touchedfiles:", "reportanalyzer", "warnaserror"];

    /// <summary>Gets the directory that relative compiler paths start from.</summary>
    public string ProjectDirectory { get; } = Path.GetDirectoryName(project)!;

    /// <summary>Gets the compiler arguments of the project.</summary>
    public IReadOnlyList<string> CompilerArguments { get; private set; } = [];

    /// <summary>Gets the source files that the project's generators add.</summary>
    public IReadOnlyList<string> GeneratedFiles { get; private set; } = [];

    /// <summary>Reads the compiler arguments and runs the generators.</summary>
    /// <returns>1 when the build of the project failed, 2 when the repeated compilation failed, or 0.</returns>
    public int Run()
    {
        if (recorded is null)
        {
            return 1;
        }

        CompilerArguments = recorded[3..];
        return Generate(recorded[2]);
    }

    /// <summary>Starts dotnet in a directory and passes its standard output on.</summary>
    /// <param name="directory">The working directory.</param>
    /// <param name="arguments">The arguments of dotnet.</param>
    /// <param name="error">Receives the standard output.</param>
    /// <returns>The exit code.</returns>
    public static int Start(string directory, IEnumerable<string> arguments, TextWriter error)
    {
        // WHY: the compiler server keeps the generators loaded, which matters when a scan measures many projects.
        var start = DotnetStartInfo.CreateWithCompilerServer(directory, arguments);
        start.RedirectStandardError = false;
        using var process = Process.Start(start)!;
        while (process.StandardOutput.ReadLine() is { } line)
        {
            error.WriteLine(line);
        }

        process.WaitForExit();
        return process.ExitCode;
    }

    private int Generate(string compilerDirectory)
    {
        var generated = Directory.CreateDirectory(Path.Combine(work, "generated")).FullName;
        var response = Path.Combine(work, "compile.rsp");
        File.WriteAllLines(response,
        [
            .. CompilerArguments.Where(static argument => !IsReplaced(argument)),
            $"/out:\"{Path.Combine(work, "measured.dll")}\"",
            $"/generatedfilesout:\"{generated}\"",
            "/skipanalyzers+",
            "/warn:0"
        ]);

        // WHY: the compiler server that the build uses keeps the generators loaded, which matters when a scan measures many projects.
        var compiled = Start(ProjectDirectory, [Path.Combine(compilerDirectory, "bincore", "csc.dll"), "/noconfig", "/nologo", "/shared", "@" + response], error);
        GeneratedFiles = [.. Directory.EnumerateFiles(generated, "*.cs", SearchOption.AllDirectories).Order(StringComparer.Ordinal)];
        return compiled == 0 ? 0 : 2;
    }

    private static bool IsReplaced(string argument) =>
        argument is ['/' or '-', .. var name]
        && (name is "noconfig" || ReplacedOptions.Any(option => name.StartsWith(option, StringComparison.OrdinalIgnoreCase)));
}
