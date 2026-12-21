using Microsoft.CodeAnalysis;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Blazor.CodeFixes.Tests.Unit;

/// <summary>Assertions on the component after a code fix.</summary>
internal static class CodeFixShouldExtensions
{
    /// <summary>Asserts that the workspace's compilation has no errors.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <returns>A task that completes when the compilation has been checked.</returns>
    public static async Task ShouldCompile(this CodeFixWorkspace workspace)
    {
        var compilationDiagnostics = await workspace.GetCompilationDiagnostics();
        compilationDiagnostics.Where(static candidate => candidate.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
    }
}
