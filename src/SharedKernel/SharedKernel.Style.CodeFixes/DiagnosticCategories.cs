using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Looks up diagnostic categories, which <c>[SuppressMessage]</c> requires, for the SKSTYLE026 code fix.</summary>
internal static class DiagnosticCategories
{
    /// <summary>
    /// Returns the category of each diagnostic ID as the analyzers loaded for the project declare it, or <see langword="null"/>
    /// when an ID has no declaring analyzer.
    /// </summary>
    /// <param name="project">The project whose analyzers are read.</param>
    /// <param name="codes">The diagnostic IDs.</param>
    internal static string[]? Find(Project project, IReadOnlyList<string> codes)
    {
        var categories = project.AnalyzerReferences
            .SelectMany(static reference => reference.GetAnalyzers(LanguageNames.CSharp))
            .SelectMany(static analyzer => analyzer.SupportedDiagnostics)
            .GroupBy(static descriptor => descriptor.Id, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, static group => group.First().Category, StringComparer.OrdinalIgnoreCase);
        var result = new string[codes.Count];
        for (var index = 0; index < codes.Count; index++)
        {
            if (!categories.TryGetValue(codes[index], out var category))
            {
                return null;
            }

            result[index] = category;
        }

        return result;
    }
}
