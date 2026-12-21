using System.Reflection;
using System.Text.RegularExpressions;

namespace SharedKernel.CI.Tool.Tests.Conventions;

/// <summary>Reads the rule constants and the release tables of the analyzer projects for <see cref="RuleIdConventionTests"/>.</summary>
internal static partial class RuleIdSources
{
    /// <summary>Gets the names and values of the public string constants of a type.</summary>
    /// <param name="type">The type that declares the constants.</param>
    internal static Dictionary<string, string> Constants(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(static field => field.IsLiteral)
            .ToDictionary(static field => field.Name, static field => (string)field.GetRawConstantValue()!, StringComparer.Ordinal);

    /// <summary>Gets the rules that the analyzer release files of the SharedKernel projects list.</summary>
    internal static List<(string Id, string Category)> ShippedRules() =>
        [.. Directory.EnumerateFiles(Path.Combine(PackagingConventionTestFiles.GetRepositoryRoot(), "src", "SharedKernel"), "AnalyzerReleases.*.md", SearchOption.AllDirectories)
            .SelectMany(static file => RuleRow().Matches(File.ReadAllText(file)))
            .Select(static match => (Id: match.Groups["id"].Value, Category: match.Groups["category"].Value))];

    [GeneratedRegex(@"^(?<id>SK[A-Z]+[0-9]+) \| (?<category>[^|]+?) \|", RegexOptions.Multiline)]
    private static partial Regex RuleRow();
}
