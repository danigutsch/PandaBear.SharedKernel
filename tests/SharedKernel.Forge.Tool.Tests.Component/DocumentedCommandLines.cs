using System.CommandLine.Parsing;

namespace SharedKernel.Forge.Tool.Tests.Component;

/// <summary>Finds the command lines that the README of the tool documents.</summary>
internal static class DocumentedCommandLines
{
    /// <summary>Reads the README of the tool from the repository.</summary>
    public static string ReadToolReadme() =>
        File.ReadAllText(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.Forge.Tool", "README.md"));

    /// <summary>Returns every <c>dotnet forge</c> command line of <paramref name="markdown"/>.</summary>
    public static string[] Find(string markdown) => [.. ReadmeCommandLines.Find(markdown, "dotnet forge")];

    /// <summary>Splits a command line into the arguments after <c>dotnet forge</c>.</summary>
    public static string[] Arguments(string commandLine) => [.. CommandLineParser.SplitCommandLine(commandLine)];
}
