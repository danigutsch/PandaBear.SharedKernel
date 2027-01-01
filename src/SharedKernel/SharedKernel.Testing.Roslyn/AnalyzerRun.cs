using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Testing.Roslyn;

/// <summary>Runs one analyzer over a compilation and returns what it reports.</summary>
public static class AnalyzerRun
{
    /// <summary>Runs <paramref name="analyzer"/> over <paramref name="compilation"/> without analyzer config options.</summary>
    /// <param name="compilation">The compilation to analyze.</param>
    /// <param name="analyzer">The analyzer under test.</param>
    /// <param name="ct">Cancels the analysis.</param>
    /// <returns>The diagnostics the analyzer reported, without the compiler's own.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="compilation"/> or <paramref name="analyzer"/> is <see langword="null"/>.</exception>
    public static async Task<ImmutableArray<Diagnostic>> GetDiagnostics(
        Compilation compilation,
        DiagnosticAnalyzer analyzer,
        CancellationToken ct) =>
        await GetDiagnostics(compilation, analyzer, new TestAnalyzerConfigOptionsProvider(null), ct).ConfigureAwait(false);

    /// <summary>Runs <paramref name="analyzer"/> over <paramref name="compilation"/> with the given global analyzer config options.</summary>
    /// <param name="compilation">The compilation to analyze.</param>
    /// <param name="analyzer">The analyzer under test.</param>
    /// <param name="globalOptions">The global <c>.editorconfig</c> options the analyzer reads, or <see langword="null"/> for none.</param>
    /// <param name="ct">Cancels the analysis.</param>
    /// <returns>The diagnostics the analyzer reported, without the compiler's own.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="compilation"/> or <paramref name="analyzer"/> is <see langword="null"/>.</exception>
    public static async Task<ImmutableArray<Diagnostic>> GetDiagnostics(
        Compilation compilation,
        DiagnosticAnalyzer analyzer,
        ImmutableDictionary<string, string>? globalOptions,
        CancellationToken ct) =>
        await GetDiagnostics(compilation, analyzer, new TestAnalyzerConfigOptionsProvider(globalOptions), ct).ConfigureAwait(false);

    /// <summary>Runs <paramref name="analyzer"/> over <paramref name="compilation"/> with the given analyzer config options, for example per-file options.</summary>
    /// <param name="compilation">The compilation to analyze.</param>
    /// <param name="analyzer">The analyzer under test.</param>
    /// <param name="optionsProvider">The analyzer config options the analyzer reads.</param>
    /// <param name="ct">Cancels the analysis.</param>
    /// <returns>The diagnostics the analyzer reported, without the compiler's own.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="compilation"/>, <paramref name="analyzer"/>, or <paramref name="optionsProvider"/> is <see langword="null"/>.</exception>
    public static async Task<ImmutableArray<Diagnostic>> GetDiagnostics(
        Compilation compilation,
        DiagnosticAnalyzer analyzer,
        AnalyzerConfigOptionsProvider optionsProvider,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(analyzer);
        ArgumentNullException.ThrowIfNull(optionsProvider);
        return await GetDiagnostics(compilation, analyzer, [], optionsProvider, ct).ConfigureAwait(false);
    }

    /// <summary>Runs <paramref name="analyzer"/> over <paramref name="compilation"/> with the given <c>AdditionalFiles</c>, for example a catalog the analyzer reads.</summary>
    /// <param name="compilation">The compilation to analyze.</param>
    /// <param name="analyzer">The analyzer under test.</param>
    /// <param name="additionalFiles">The additional files the analyzer reads; <see cref="TestAdditionalText"/> supplies one from memory.</param>
    /// <param name="optionsProvider">The analyzer config options the analyzer reads, or <see langword="null"/> for none.</param>
    /// <param name="ct">Cancels the analysis.</param>
    /// <returns>The diagnostics the analyzer reported, including those located in an additional file, without the compiler's own.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="compilation"/> or <paramref name="analyzer"/> is <see langword="null"/>.</exception>
    public static async Task<ImmutableArray<Diagnostic>> GetDiagnostics(
        Compilation compilation,
        DiagnosticAnalyzer analyzer,
        ImmutableArray<AdditionalText> additionalFiles,
        AnalyzerConfigOptionsProvider? optionsProvider,
        CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(analyzer);
        optionsProvider ??= new TestAnalyzerConfigOptionsProvider(null);
        var options = new CompilationWithAnalyzersOptions(
            new AnalyzerOptions(additionalFiles.IsDefault ? [] : additionalFiles),
            onAnalyzerException: null,
            concurrentAnalysis: true,
            logAnalyzerExecutionTime: false,
            reportSuppressedDiagnostics: false,
            analyzerExceptionFilter: null,
            _ => optionsProvider);
        return await compilation.WithAnalyzers([analyzer], options)
            .GetAnalyzerDiagnosticsAsync(ct)
            .ConfigureAwait(false);
    }
}
