using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Domain.Analyzers.Tests.Unit;

/// <summary>Compiles test source against the default usings and runs the domain analyzer over it.</summary>
internal static class AnalyzerTestHarness
{
    private const string DefaultUsings = """
        using System;
        using System.Collections;
        using System.Collections.Frozen;
        using System.Collections.Generic;
        using System.Collections.Immutable;
        using System.Collections.ObjectModel;

        """;

    /// <summary>Compiles the source as the given file path and returns the diagnostics reported by DomainAnalyzer, throwing when the source has compile errors.</summary>
    public static async Task<ImmutableArray<Diagnostic>> GetAnalyzerDiagnostics(string source, string path = "TestSource.cs")
    {
        var compilation = CreateCompilation(source, path);
        var analyzer = new DomainAnalyzer();
        return await AnalyzerRun.GetDiagnostics(compilation, analyzer, TestContext.Current.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the diagnostics of a source whose build shows the compiler this value of <c>SharedKernelDomainProject</c>.</summary>
    public static async Task<ImmutableArray<Diagnostic>> GetProjectDiagnostics(string source, string domainProject)
    {
        var options = ImmutableDictionary<string, string>.Empty.Add("build_property.SharedKernelDomainProject", domainProject);
        return await AnalyzerRun.GetDiagnostics(
                CreateCompilation(source, "TestSource.cs"),
                new DomainAnalyzer(),
                options,
                TestContext.Current.CancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Returns the full source line on which the diagnostic starts, throwing when the diagnostic has no source location.</summary>
    public static string GetReportedLine(Diagnostic diagnostic)
    {
        var sourceTree = diagnostic.Location.SourceTree
            ?? throw new InvalidOperationException("The diagnostic has no source location.");
        var text = sourceTree.GetText();
        return text.Lines.GetLineFromPosition(diagnostic.Location.SourceSpan.Start).ToString();
    }

    private static CSharpCompilation CreateCompilation(string source, string path)
    {
        var compilation = Testing.Roslyn.AnalyzerTestHarness.CreateCompilation(
            source,
            DefaultUsings,
            assemblyName: "SharedKernel.Domain.Analyzers.Tests.Unit.Dynamic",
            path: path);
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
