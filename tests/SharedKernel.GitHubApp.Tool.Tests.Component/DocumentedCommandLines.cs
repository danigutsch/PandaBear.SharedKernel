using System.CommandLine.Parsing;

namespace SharedKernel.GitHubApp.Tool.Tests.Component;

/// <summary>Finds the tool command lines that the tool README documents.</summary>
internal static class DocumentedCommandLines
{
    /// <summary>Reads the tool README from the repository that contains the test output directory.</summary>
    public static string ReadToolReadme() =>
        File.ReadAllText(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.GitHubApp.Tool", "README.md"));

    /// <summary>Returns the arguments of every line and inline code span that runs the tool, as <c>dotnet github-app</c>.</summary>
    public static string[] Find(string markdown) => [.. ReadmeCommandLines.Find(markdown, "dotnet github-app")];

    /// <summary>Splits a documented command line.</summary>
    public static string[] Arguments(string commandLine) => [.. CommandLineParser.SplitCommandLine(commandLine)];
}
