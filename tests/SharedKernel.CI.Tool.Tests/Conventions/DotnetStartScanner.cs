using System.Text.RegularExpressions;
using SharedKernel.IO;

namespace SharedKernel.CI.Tool.Tests.Conventions;

/// <summary>Finds source files that describe a <c>dotnet</c> child process without <c>DotnetStartInfo</c>.</summary>
internal static partial class DotnetStartScanner
{
    private const string SharedDescription = "src/SharedKernel/SharedKernel.Processes/DotnetStartInfo.cs";

    // The file-based programs of .github run on a machine that ends with its job.
    private static readonly string[] Folders = ["src", "tools", "tests", "benchmarks", "samples"];

    /// <summary>Returns the repository paths of the files with a direct start, sorted.</summary>
    public static string[] FindFiles(string root) =>
    [
        .. Folders
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Where(static path => path != SharedDescription && !path.Contains("/obj/", StringComparison.Ordinal) && !path.Contains("/bin/", StringComparison.Ordinal))
            .Where(path => StartsDirectly(BoundedReader.ReadAllText(Path.Combine(root, path), BoundedReader.TextFileLimit)))
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>Returns whether <paramref name="code"/> creates or starts a process with <c>dotnet</c> as its program.</summary>
    public static bool StartsDirectly(string code) => DirectStart().IsMatch(code);

    [GeneratedRegex("""(ProcessStartInfo(\s+\w+\s*=\s*new)?\(|FileName\s*=|Process\.Start\()\s*([\w.]+\.(Resolve|Find)\(\s*)?("dotnet(\.exe)?"|dotnet\b)""", RegexOptions.CultureInvariant)]
    private static partial Regex DirectStart();
}
