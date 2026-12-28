using System.CommandLine.Parsing;
using System.Text.RegularExpressions;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Finds the tool command lines that the tool README documents.</summary>
internal static partial class DocumentedCommandLines
{
    /// <summary>Reads the tool README from the repository that contains the test output directory.</summary>
    public static string ReadToolReadme() =>
        File.ReadAllText(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.GitHubApp.Tool", "README.md"));

    /// <summary>
    /// Returns the arguments of every line and inline code span that runs the tool as <c>dotnet github-app</c>, then those of
    /// every <c>ExecStart=</c> line and command substitution that runs it.
    /// </summary>
    public static string[] Find(string markdown) =>
    [
        .. ReadmeCommandLines.Find(markdown, "dotnet github-app"),
        .. EmbeddedCommandLine().Matches(markdown).Select(static match => match.Groups["arguments"].Value),
    ];

    /// <summary>Splits a documented command line.</summary>
    public static string[] Arguments(string commandLine) => [.. CommandLineParser.SplitCommandLine(commandLine)];

    [GeneratedRegex(@"(?:^ExecStart=\S*/github-app|\$\(dotnet github-app) (?<arguments>[^)\r\n]+)", RegexOptions.CultureInvariant | RegexOptions.Multiline)]
    private static partial Regex EmbeddedCommandLine();
}
