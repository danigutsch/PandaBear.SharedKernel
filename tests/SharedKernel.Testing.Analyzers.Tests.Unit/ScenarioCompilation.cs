using Microsoft.CodeAnalysis;

namespace SharedKernel.Testing.Analyzers.Tests.Unit;

/// <summary>Stops a scenario whose own source does not compile, since an analyzer test over broken source proves nothing.</summary>
internal static class ScenarioCompilation
{
    /// <summary>Throws when the diagnostics hold compiler errors, which means the scenario source is wrong, not the analyzer.</summary>
    /// <param name="diagnostics">The compiler or emit diagnostics of a scenario.</param>
    /// <exception cref="InvalidOperationException">The scenario source has compiler errors.</exception>
    public static void ThrowIfBroken(IEnumerable<Diagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        var errors = diagnostics
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(static diagnostic => diagnostic.ToString())
            .ToArray();
        if (errors.Length > 0)
        {
            throw new InvalidOperationException("The scenario source does not compile:" + Environment.NewLine + string.Join(Environment.NewLine, errors));
        }
    }
}
