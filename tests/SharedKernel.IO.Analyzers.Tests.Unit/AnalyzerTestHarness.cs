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

        """;

    /// <summary>
    /// Compiles the given source with default usings, as production code or with a reference to xUnit, under the given assembly name and file path.
    /// </summary>
    public static CSharpCompilation CreateCompilation(
        string source,
        string assemblyName = "SharedKernel.IO.Analyzers.Tests.Unit.Dynamic",
        string path = "TestSource.cs",
        bool testCode = false)
    {
        var compilation = Testing.Roslyn.AnalyzerTestHarness.CreateCompilation(
            source,
            DefaultUsings,
            assemblyName: assemblyName,
            path: path);
        return testCode ? compilation : compilation.WithoutTestFramework();
    }

    /// <summary>
    /// Compiles the given source and returns the diagnostics reported by IOAnalyzer.
    /// </summary>
    public static async Task<ImmutableArray<Diagnostic>> GetAnalyzerDiagnostics(
        string source,
        string assemblyName = "SharedKernel.IO.Analyzers.Tests.Unit.Dynamic",
        string path = "TestSource.cs",
        bool testCode = false)
    {
        var compilation = CreateCompilation(source, assemblyName, path, testCode);
        var errors = compilation.GetDiagnostics().Where(static d => d.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length > 0)
        {
            throw new InvalidOperationException("Test source does not compile: " + string.Join("; ", errors.Select(static d => d.ToString())));
        }

        var analyzer = new IOAnalyzer();
        return await AnalyzerRun.GetDiagnostics(compilation, analyzer, TestContext.Current.CancellationToken).ConfigureAwait(false);
    }

}
