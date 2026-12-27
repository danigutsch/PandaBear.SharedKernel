using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace SharedKernel.RuleDocumentation;

/// <summary>Reads the descriptors of the analyzer or source generator under test, its release files and the READMEs for <see cref="RuleDocumentationConventionTests"/>.</summary>
internal static partial class RuleDocumentationSources
{
    private const string TestProjectSuffix = ".Tests.Unit";

    /// <summary>Gets the name of the project under test: the name of the test assembly without <c>.Tests.Unit</c>.</summary>
    internal static string Project { get; } = typeof(RuleDocumentationSources).Assembly.GetName().Name![..^TestProjectSuffix.Length];

    /// <summary>Gets the rule identifiers that the release files of the project under test list.</summary>
    internal static List<string> ReleasedRuleIds() =>
        [.. Directory.EnumerateFiles(Path.Combine(SourceDirectory(), Project), "AnalyzerReleases.*.md")
            .SelectMany(static file => ReleaseRow().Matches(File.ReadAllText(file)))
            .Select(static match => match.Groups["id"].Value)
            .Distinct(StringComparer.Ordinal)];

    /// <summary>Gets the descriptors that the static fields and properties of the assembly under test hold.</summary>
    internal static List<DocumentedRule> Rules()
    {
        const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var assembly = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, Project + ".dll"));
        return [.. assembly.GetTypes()
            .Where(static type => !type.ContainsGenericParameters)
            .SelectMany(static type => type.GetFields(Statics)
                .Where(static field => field.FieldType == typeof(DiagnosticDescriptor))
                .Select(static field => (DiagnosticDescriptor?)field.GetValue(null))
                .Concat(type.GetProperties(Statics)
                    .Where(static property => property.PropertyType == typeof(DiagnosticDescriptor) && property.GetIndexParameters().Length == 0)
                    .Select(static property => (DiagnosticDescriptor?)property.GetValue(null))))
            .OfType<DiagnosticDescriptor>()
            .DistinctBy(static descriptor => descriptor.Id)
            .Select(static descriptor => new DocumentedRule(descriptor))];
    }

    /// <summary>Returns whether the README of a project has a heading that is the rule identifier alone.</summary>
    /// <param name="project">The project name.</param>
    /// <param name="id">The rule identifier.</param>
    internal static bool HasSection(string project, string id) =>
        Readme(project) is { } text && Regex.IsMatch(text, $@"^#{{2,6}} `?{Regex.Escape(id)}`?[ \t]*\r?$", RegexOptions.Multiline);

    /// <summary>Gets the severity cells of the README table rows of a project that start with the rule identifier.</summary>
    /// <param name="project">The project name.</param>
    /// <param name="id">The rule identifier.</param>
    internal static List<string> SeverityCells(string project, string id) =>
        Readme(project) is { } text
            ? [.. Regex.Matches(text, $@"^\| *`{Regex.Escape(id)}` *\| *(?<severity>[^|]*?) *\|", RegexOptions.Multiline).Select(static match => match.Groups["severity"].Value)]
            : [];

    private static string? Readme(string project)
    {
        var path = Path.Combine(SourceDirectory(), project, "README.md");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private static string SourceDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SharedKernel.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? throw new DirectoryNotFoundException("No directory above the tests holds SharedKernel.slnx."), "src", "SharedKernel");
    }

    [GeneratedRegex(@"^(?<id>[A-Z]+[0-9]+) \|", RegexOptions.Multiline)]
    private static partial Regex ReleaseRow();
}
