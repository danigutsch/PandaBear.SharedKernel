using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.CodeFixes;

/// <summary>Tells whether an added <see langword="await"/> must call <c>ConfigureAwait(false)</c> to satisfy CA2007 in a file.</summary>
internal static class ConfigureAwaitPolicy
{
    private const string RuleId = "CA2007";

    /// <summary>Returns true when CA2007 is reported for the syntax tree, from its analyzer configuration or the project options.</summary>
    public static bool IsRequired(Compilation compilation, SyntaxTree tree, CancellationToken ct)
    {
        var options = compilation.Options;
        if (options.SyntaxTreeOptionsProvider is { } provider && provider.TryGetDiagnosticValue(tree, RuleId, ct, out var severity))
        {
            return IsReported(severity);
        }

        if (options.SpecificDiagnosticOptions.TryGetValue(RuleId, out severity))
        {
            return IsReported(severity);
        }

        return options.SyntaxTreeOptionsProvider is { } global
            && global.TryGetGlobalDiagnosticValue(RuleId, ct, out severity)
            && IsReported(severity);
    }

    private static bool IsReported(ReportDiagnostic severity) =>
        severity is ReportDiagnostic.Warn or ReportDiagnostic.Error or ReportDiagnostic.Info;
}
