using System.Globalization;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>
/// The analyzer rules that a repository must keep enforced, which <c>verify-analyzer-policy</c> checks.
/// </summary>
/// <param name="ProtectedRules">The diagnostic IDs that no project may hide, such as <c>SKASPNET002</c>, or a prefix and <c>*</c> for every rule of a family, such as <c>SK*</c>.</param>
/// <param name="Sources">Path patterns of the tracked C# files that the protected analyzers apply to, which are scanned for suppressions and generated-code markers.</param>
/// <param name="AnalyzerPackages">The package IDs whose analyzers report the protected rules; their analyzer assets must reach every project that references them.</param>
/// <param name="Catalogs">The catalog files that an analyzer reads as additional files, and the projects that must receive each.</param>
/// <param name="Exclude">Tracked C# files among <paramref name="Sources"/> that are not scanned, each with the reason.</param>
/// <param name="AllowedGeneratedSections">The exact section headers, without brackets, of tracked config files in which <c>generated_code = true</c> is accepted, such as <c>**/Migrations/*.cs</c>.</param>
/// <param name="Exceptions">The protected rules that one tracked analyzer config file may lower, each with the reason.</param>
internal sealed record AnalyzerPolicyConfiguration(
    string[] ProtectedRules,
    string[] Sources,
    string[]? AnalyzerPackages = null,
    IReadOnlyList<AnalyzerCatalogRequirement>? Catalogs = null,
    IReadOnlyList<ReferenceExclusion>? Exclude = null,
    string[]? AllowedGeneratedSections = null,
    IReadOnlyList<AnalyzerRuleException>? Exceptions = null)
{
    private const string PatternRule = " must be a repository-relative path pattern with '/' separators and without empty, '.', or '..' segments.";

    /// <summary>Returns whether <paramref name="id"/> is one of the protected rules or has the prefix of a protected family.</summary>
    public bool Protects(string id) => ProtectedRules.Any(rule => rule[^1] == '*'
        ? id.StartsWith(rule[..^1], StringComparison.OrdinalIgnoreCase)
        : string.Equals(id, rule, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Describes the first invalid value with its JSON path, or returns <see langword="null"/> when the section is valid.
    /// </summary>
    public string? FindError() =>
        FindRulesError()
        ?? FindSourcesError()
        ?? FindElementError("$.analyzerPolicy.allowedGeneratedSections", AllowedGeneratedSections, static section => !string.IsNullOrWhiteSpace(section) && !section.Any(char.IsControl), " must be a section header of an editorconfig file.")
        ?? FindElementError(
            "$.analyzerPolicy.analyzerPackages",
            AnalyzerPackages,
            static package => !string.IsNullOrWhiteSpace(package) && !package.Any(static character => char.IsWhiteSpace(character) || char.IsControl(character)),
            " must be a package ID without white space.")
        ?? FindCatalogsError()
        ?? FindExcludeError()
        ?? FindExceptionsError();

    private string? FindRulesError()
    {
        if (ProtectedRules.Length == 0)
        {
            return "$.analyzerPolicy.protectedRules must name at least one diagnostic ID.";
        }

        return FindElementError("$.analyzerPolicy.protectedRules", ProtectedRules, static rule => IsDiagnosticId(rule) || IsPrefix(rule), " must be a diagnostic ID of letters followed by digits, such as SKASPNET002, or letters followed by '*', such as SK*.")
            ?? (ProtectedRules.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ProtectedRules.Length ? "$.analyzerPolicy.protectedRules repeats a diagnostic ID." : null);
    }

    private string? FindSourcesError() =>
        Sources.Length == 0
            ? "$.analyzerPolicy.sources must name at least one pattern."
            : FindElementError("$.analyzerPolicy.sources", Sources, RepositoryPath.IsValid, PatternRule);

    private string? FindCatalogsError()
    {
        for (var index = 0; Catalogs is not null && index < Catalogs.Count; index++)
        {
            var catalog = Catalogs[index];
            var element = Element("$.analyzerPolicy.catalogs", index);
            if (string.IsNullOrWhiteSpace(catalog.FileName) || catalog.FileName.Any(static character => character is '/' or '\\' or '*' or '?' || char.IsControl(character)))
            {
                return element + ".fileName must be a plain file name.";
            }

            if (catalog.Projects.Length == 0)
            {
                return element + ".projects must name at least one pattern.";
            }

            if (FindElementError(element + ".projects", catalog.Projects, RepositoryPath.IsValid, PatternRule) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private string? FindExcludeError()
    {
        for (var index = 0; Exclude is not null && index < Exclude.Count; index++)
        {
            var (path, reason) = Exclude[index];
            var element = Element("$.analyzerPolicy.exclude", index);
            if (!RepositoryPath.IsValid(path))
            {
                return element + ".path" + PatternRule;
            }

            if (string.IsNullOrWhiteSpace(reason) || reason.Any(char.IsControl))
            {
                return element + ".reason must explain the exclusion in one line.";
            }
        }

        return null;
    }

    private string? FindExceptionsError()
    {
        for (var index = 0; Exceptions is not null && index < Exceptions.Count; index++)
        {
            var (rule, path, reason) = Exceptions[index];
            var element = Element("$.analyzerPolicy.exceptions", index);
            if (!IsDiagnosticId(rule) || !Protects(rule))
            {
                return element + ".rule must be the diagnostic ID of one protected rule.";
            }

            if (!RepositoryPath.IsValid(path) || path.Contains('*', StringComparison.Ordinal))
            {
                return element + ".path must be the repository-relative path of one analyzer config file.";
            }

            if (string.IsNullOrWhiteSpace(reason) || reason.Any(char.IsControl))
            {
                return element + ".reason must explain the exception in one line.";
            }
        }

        return null;
    }

    /// <summary>Describes the first value that <paramref name="isValid"/> refuses, or returns <see langword="null"/>.</summary>
    private static string? FindElementError(string path, string[]? values, Func<string, bool> isValid, string requirement)
    {
        for (var index = 0; values is not null && index < values.Length; index++)
        {
            if (!isValid(values[index]))
            {
                return Element(path, index) + requirement;
            }
        }

        return null;
    }

    private static bool IsPrefix(string rule) => rule.Length > 1 && rule[^1] == '*' && rule[..^1].All(char.IsAsciiLetter);

    private static bool IsDiagnosticId(string id)
    {
        var digits = id.Length;
        while (digits > 0 && char.IsAsciiDigit(id[digits - 1]))
        {
            digits--;
        }

        return digits > 0 && digits < id.Length && id[..digits].All(char.IsAsciiLetter);
    }

    private static string Element(string path, int index) => path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]";
}
