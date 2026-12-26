using System.CommandLine.Parsing;

namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Reads the README of the tool from the repository that contains the test output directory.</summary>
internal static class ToolReadme
{
    /// <summary>Returns the text with <c>\n</c> line endings.</summary>
    public static string Read() =>
        File.ReadAllText(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.Backups.Tool", "README.md"))
            .ReplaceLineEndings("\n");

    /// <summary>Returns every documented command line without the name of the tool.</summary>
    public static string[] CommandLines()
    {
        var readme = Read();
        return [.. ReadmeCommandLines.Find(readme, "dotnet backups"), .. ReadmeCommandLines.Find(readme, "dotnet tool run backups --")];
    }

    /// <summary>Splits a command line into its arguments.</summary>
    public static string[] Arguments(string commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);
        return [.. CommandLineParser.SplitCommandLine(commandLine)];
    }
}
