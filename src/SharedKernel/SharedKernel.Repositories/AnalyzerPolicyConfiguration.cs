using System.Globalization;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>
/// The analyzer rules that a repository must keep enforced, which <c>verify-analyzer-policy</c> checks.
/// </summary>
/// <param name="ProtectedRules">The diagnostic IDs that no project may hide, such as <c>SKASPNET002</c>.</param>
/// <param name="Sources">Path patterns of the tracked C# files that the protected analyzers apply to, which are scanned for suppressions and generated-code markers.</param>
/// <param name="AnalyzerPackages">The package IDs whose analyzers report the protected rules; their analyzer assets must reach every project that references them.</param>
/// <param name="Catalogs">The catalog files that an analyzer reads as additional files, and the projects that must receive each.</param>
/// <param name="Exclude">Tracked C# files among <paramref name="Sources"/> that are not scanned, each with the reason.</param>
/// <param name="AllowedGeneratedSections">The exact section headers, without brackets, of tracked config files in which <c>generated_code = true</c> is accepted, such as <c>**/Migrations/*.cs</c>.</param>
internal sealed record AnalyzerPolicyConfiguration(
    string[] ProtectedRules,
    string[] Sources,
    string[]? AnalyzerPackages = null,
    IReadOnlyList<AnalyzerCatalogRequirement>? Catalogs = null,
    IReadOnlyList<ReferenceExclusion>? Exclude = null,
    string[]? AllowedGeneratedSections = null)
{
    private const string PatternRule = " must be a repository-relative path pattern with '/' separators and without empty, '.', or '..' segments.";

    /// <summary>
    /// Describes the first invalid value with its JSON path, or returns <see langword="null"/> when the section is valid.
    /// </summary>
    public string? FindError()
    {
        if (ProtectedRules.Length == 0)
        {
            return "$.analyzerPolicy.protectedRules must name at least one diagnostic ID.";
        }

        for (var index = 0; index < ProtectedRules.Length; index++)
        {
            if (!IsDiagnosticId(ProtectedRules[index]))
            {
                return Element("$.analyzerPolicy.protectedRules", index) + " must be a diagnostic ID of letters followed by digits, such as SKASPNET002.";
            }
        }

        if (ProtectedRules.Distinct(StringComparer.OrdinalIgnoreCase).Count() != ProtectedRules.Length)
        {
            return "$.analyzerPolicy.protectedRules repeats a diagnostic ID.";
        }

        if (Sources.Length == 0)
        {
            return "$.analyzerPolicy.sources must name at least one pattern.";
        }

        for (var index = 0; index < Sources.Length; index++)
        {
            if (!RepositoryPath.IsValid(Sources[index]))
            {
                return Element("$.analyzerPolicy.sources", index) + PatternRule;
            }
        }

        for (var index = 0; AllowedGeneratedSections is not null && index < AllowedGeneratedSections.Length; index++)
        {
            if (string.IsNullOrWhiteSpace(AllowedGeneratedSections[index]) || AllowedGeneratedSections[index].Any(char.IsControl))
            {
                return Element("$.analyzerPolicy.allowedGeneratedSections", index) + " must be a section header of an editorconfig file.";
            }
        }

        for (var index = 0; AnalyzerPackages is not null && index < AnalyzerPackages.Length; index++)
        {
            if (string.IsNullOrWhiteSpace(AnalyzerPackages[index]) || AnalyzerPackages[index].Any(static character => char.IsWhiteSpace(character) || char.IsControl(character)))
            {
                return Element("$.analyzerPolicy.analyzerPackages", index) + " must be a package ID without white space.";
            }
        }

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

            for (var project = 0; project < catalog.Projects.Length; project++)
            {
                if (!RepositoryPath.IsValid(catalog.Projects[project]))
                {
                    return Element(element + ".projects", project) + PatternRule;
                }
            }
        }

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
