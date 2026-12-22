using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Stops a scenario whose own source does not compile, since an analyzer test over broken source proves nothing.</summary>
internal static class ScenarioCompilation
{
    /// <summary>Throws when the compilation has errors, which means the scenario source is wrong, not the analyzer.</summary>
    /// <param name="compilation">The compilation a scenario built.</param>
    /// <param name="cancellationToken">Cancels the compilation.</param>
    /// <exception cref="InvalidOperationException">The scenario source has compiler errors.</exception>
    public static void ThrowIfBroken(Compilation compilation, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        var errors = compilation.GetDiagnostics(cancellationToken)
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .Select(static diagnostic => diagnostic.ToString())
            .ToArray();
        if (errors.Length > 0)
        {
            throw new InvalidOperationException("The scenario source does not compile:" + Environment.NewLine + string.Join(Environment.NewLine, errors));
        }
    }
}
