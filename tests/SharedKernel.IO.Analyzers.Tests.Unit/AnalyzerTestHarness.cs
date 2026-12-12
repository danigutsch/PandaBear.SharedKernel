using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.IO.Analyzers.Tests.Unit;

/// <summary>
/// Builds in-memory compilations and runs IOAnalyzer over them for the IO analyzer tests.
/// </summary>
internal static class AnalyzerTestHarness
{
    private const string DefaultUsings = """
        using System;
        using System.Collections.Generic;
        using System.IO;
        using System.Threading;
        using System.Threading.Tasks;
        using Microsoft.AspNetCore.Http;
        using System.Net.Http;
        using Xunit;

        """;

    /// <summary>
    /// Compiles the given source with default usings and the xUnit assembly referenced, under the given assembly name and file path.
    /// </summary>
    public static CSharpCompilation CreateCompilation(
        string source,
        string assemblyName = "SharedKernel.IO.Analyzers.Tests.Unit.Dynamic",
        string path = "TestSource.cs")
    {
        return Testing.Roslyn.AnalyzerTestHarness.CreateCompilation(
            source,
            DefaultUsings,
            [typeof(FactAttribute).Assembly],
            assemblyName,
            path);
    }

    /// <summary>
    /// Compiles the given source and returns the diagnostics reported by IOAnalyzer.
    /// Diagnostics that are disabled by default run only when listed in <paramref name="enabledDiagnostics"/>.
    /// </summary>
    public static async Task<ImmutableArray<Diagnostic>> GetAnalyzerDiagnostics(
        string source,
        string assemblyName = "SharedKernel.IO.Analyzers.Tests.Unit.Dynamic",
        string path = "TestSource.cs",
        IEnumerable<string>? enabledDiagnostics = null)
    {
        var compilation = CreateCompilation(source, assemblyName, path);
        if (enabledDiagnostics is not null)
        {
            compilation = compilation.WithOptions(compilation.Options.WithSpecificDiagnosticOptions(
                enabledDiagnostics.ToDictionary(static id => id, static _ => ReportDiagnostic.Warn)));
        }

        var errors = compilation.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length > 0)
        {
            throw new InvalidOperationException("Test source does not compile: " + string.Join("; ", errors.Select(static d => d.ToString())));
        }

        var analyzer = new IOAnalyzer();
        return await AnalyzerRun.GetDiagnostics(compilation, analyzer).ConfigureAwait(false);
    }

}
