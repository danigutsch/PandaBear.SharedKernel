using System.CommandLine.Parsing;
using System.Text.RegularExpressions;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Finds the tool command lines that the tool README documents.</summary>
internal static partial class DocumentedCommandLines
{
    /// <summary>Reads the tool README from the repository that contains the test output directory.</summary>
    public static string ReadToolReadme() =>
        File.ReadAllText(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.Secrets.Tool", "README.md"));

    /// <summary>
    /// Returns the arguments of every line and inline code span that runs the tool, as <c>dotnet secrets</c> or through
    /// <c>dotnet tool run secrets --</c>, also behind a pipe, without a trailing comment.
    /// </summary>
    public static string[] Find(string markdown) =>
        [.. ReadmeCommandLines.Find(markdown, "dotnet secrets"), .. ReadmeCommandLines.Find(markdown, "dotnet tool run secrets --"),
            .. ReadmeCommandLines.Find(string.Join('\n', BehindPipe().Matches(markdown).Select(static match => match.Groups["line"].Value)), "dotnet secrets")];

    /// <summary>Splits a documented command line.</summary>
    public static string[] Arguments(string commandLine) => [.. CommandLineParser.SplitCommandLine(commandLine)];

    [GeneratedRegex(@"\| (?<line>dotnet secrets [^`\n]+)", RegexOptions.CultureInvariant)]
    private static partial Regex BehindPipe();
}
