using System.CommandLine.Parsing;
using System.Text.RegularExpressions;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>Finds source, assembled, and installed CI tool invocations in workflows and the tool README.</summary>
internal static partial class RepositoryToolCallers
{
    private const string ArrayExpansion = "${args[@]}";

    // Sample values for shell variables that options validate.
    private static readonly Dictionary<string, string> Samples = new(StringComparer.Ordinal)
    {
        ["$GITHUB_REPOSITORY"] = "danigutsch/PandaBear.SharedKernel",
        ["$env:GITHUB_REPOSITORY"] = "danigutsch/PandaBear.SharedKernel",
        ["$SLICE"] = "library",
        ["$KEEP"] = "3",
        ["$RUN_ID"] = "1",
        ["$HEAD_SHA"] = "0123456789abcdef0123456789abcdef01234567",
        ["$version"] = "0.1.0-alpha.1.1",
        ["<name>"] = "library",
    };

    /// <summary>Reads the workflow files and the tool README under <paramref name="root"/> and returns each tool command line, expanding a bash argument array into the bare line and one line per appended value list.</summary>
    public static IEnumerable<RepositoryToolCaller> Find(string root)
    {
        // WHY: Documentation-only changes skip these tests, so only files whose changes run them are read.
        var files = Directory.EnumerateFiles(Path.Combine(root, ".github", "workflows"), "*.yml")
            .Append(Path.Combine(root, "tools", "SharedKernel.CI.Tool", "README.md"));
        foreach (var file in files)
        {
            var relativePath = Path.GetRelativePath(root, file).Replace('\\', '/');
            var text = File.ReadAllText(file).Replace("\\\n", " ", StringComparison.Ordinal);
            string[][] appendedArguments = [.. AppendedArguments().Matches(text).Select(static match => Split(match.Groups["values"].Value))];
            foreach (Match match in Invocation().Matches(text))
            {
                var arguments = Split(match.Groups["arguments"].Value);
                if (!arguments.Contains(ArrayExpansion, StringComparer.Ordinal))
                {
                    yield return new RepositoryToolCaller(relativePath, arguments);
                    continue;
                }

                // WHY: a bash array expands to nothing or to the values appended to it.
                yield return new RepositoryToolCaller(relativePath, [.. arguments.Where(static argument => argument != ArrayExpansion)]);
                foreach (var values in appendedArguments)
                {
                    yield return new RepositoryToolCaller(relativePath, [.. arguments.SelectMany(argument => argument == ArrayExpansion ? values : [argument])]);
                }
            }
        }
    }

    private static string[] Split(string commandLine) =>
        [.. CommandLineParser.SplitCommandLine(commandLine).Select(static argument => Samples.GetValueOrDefault(argument, argument))];

    [GeneratedRegex(
        """(?:(?:tools/SharedKernel\.CI\.Tool|dotnet tool run ci|dotnet ci)[^\n`]*? -- |"""
        + """dotnet "[^"\n]*/SharedKernel\.CI\.Tool\.dll" )(?<arguments>[^\n`]*)""",
        RegexOptions.CultureInvariant)]
    private static partial Regex Invocation();

    [GeneratedRegex(@"args\+=\((?<values>[^)\n]*)\)", RegexOptions.CultureInvariant)]
    private static partial Regex AppendedArguments();
}
