using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.CommandLine.Analyzers.Tests.Unit;

/// <summary>Compiles test source against the default usings and runs the thin tool wrapper analyzer over it.</summary>
internal static class AnalyzerTestHarness
{
    private const string DefaultUsings = """
        using System;
        using System.IO;
        using System.Net.Http;
        using System.Net.Http.Json;
        using System.Threading;
        using System.Threading.Tasks;

        """;

    /// <summary>Compiles the source as a class library, which has no entry point, and returns the analyzer diagnostics.</summary>
    public static async Task<ImmutableArray<Diagnostic>> GetLibraryDiagnostics(string source) =>
        await GetAnalyzerDiagnostics(source, OutputKind.DynamicallyLinkedLibrary).ConfigureAwait(false);

    /// <summary>Compiles the source as a console application, which must have an entry point, and returns the analyzer diagnostics.</summary>
    public static async Task<ImmutableArray<Diagnostic>> GetExecutableDiagnostics(string source) =>
        await GetAnalyzerDiagnostics(source, OutputKind.ConsoleApplication).ConfigureAwait(false);

    private static async Task<ImmutableArray<Diagnostic>> GetAnalyzerDiagnostics(string source, OutputKind outputKind)
    {
        var compilation = CreateCompilation(source, outputKind);
        return await AnalyzerRun.GetDiagnostics(compilation, new ThinToolWrapperAnalyzer(), cancellationToken: TestContext.Current.CancellationToken)
            .ConfigureAwait(false);
    }

    private static CSharpCompilation CreateCompilation(string source, OutputKind outputKind)
    {
        var library = Testing.Roslyn.AnalyzerTestHarness.CreateCompilation(
            source,
            DefaultUsings,
            assemblyName: "SharedKernel.CommandLine.Analyzers.Tests.Unit.Dynamic");
        var compilation = library.WithOptions(library.Options.WithOutputKind(outputKind));
        var errors = compilation.GetDiagnostics()
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();
        if (errors.Length != 0)
        {
            throw new InvalidOperationException($"Test source does not compile: {string.Join(Environment.NewLine, errors.Select(static error => error.ToString()))}");
        }

        return compilation;
    }
}
