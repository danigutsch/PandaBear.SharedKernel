using System.CommandLine.Parsing;
using SharedKernel.Backups.Restic;

namespace SharedKernel.Backups.Tool.Tests.Component;

/// <summary>Reads the README of the tool from the repository that contains the test output directory.</summary>
internal static class ToolReadme
{
    /// <summary>Returns the text with <c>\n</c> line endings.</summary>
    public static string Read() =>
        File.ReadAllText(Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.Backups.Tool", "README.md"))
            .ReplaceLineEndings("\n");

    /// <summary>Writes the documented configuration, catalog, and exclude file, and the file that the catalog declares, below a repository root.</summary>
    public static void WriteExamples(string root)
    {
        var json = Read().Split("```json\n");
        (string Path, string Content)[] files =
        [
            (BackupsConfiguration.RelativePath, json[1].Split("```")[0]),
            (BackupCatalog.RelativePath, json[2].Split("```")[0]),
            ("config/restic-excludes.txt", Read().Split("```gitignore\n")[1].Split("```")[0]),
            ("config/editor.json", "{}"),
        ];
        foreach (var (path, content) in files)
        {
            var file = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, content);
        }
    }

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
