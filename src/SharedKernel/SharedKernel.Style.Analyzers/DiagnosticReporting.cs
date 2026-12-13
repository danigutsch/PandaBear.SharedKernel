using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Reports diagnostics in code that a person wrote: source files that are not generated, and the parts of generated Razor code that
/// map to a <c>.razor</c> file.
/// </summary>
/// <remarks>
/// The compiler can only leave out generated code as a whole, which hides component code too. The analyzers therefore ask for all of it
/// and report through these methods, which repeat the compiler's test for generated code.
/// </remarks>
internal static class DiagnosticReporting
{
    /// <summary>Reports the diagnostic unless it points at generated code.</summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="diagnostic">The diagnostic to report.</param>
    public static void ReportWrittenCode(this SyntaxNodeAnalysisContext context, Diagnostic diagnostic)
    {
        if (IsWritten(diagnostic.Location, context.ContainingSymbol, context.Options, context.CancellationToken))
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    /// <summary>Reports the diagnostic unless it points at generated code.</summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="diagnostic">The diagnostic to report.</param>
    public static void ReportWrittenCode(this SyntaxTreeAnalysisContext context, Diagnostic diagnostic)
    {
        if (IsWritten(diagnostic.Location, symbol: null, context.Options, context.CancellationToken))
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    /// <summary>Reports the diagnostic unless it points at generated code.</summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="diagnostic">The diagnostic to report.</param>
    public static void ReportWrittenCode(this SymbolAnalysisContext context, Diagnostic diagnostic)
    {
        if (IsWritten(diagnostic.Location, context.Symbol, context.Options, context.CancellationToken))
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    /// <summary>Reports the diagnostic unless it points at generated code.</summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="diagnostic">The diagnostic to report.</param>
    public static void ReportWrittenCode(this OperationAnalysisContext context, Diagnostic diagnostic)
    {
        if (IsWritten(diagnostic.Location, context.ContainingSymbol, context.Options, context.CancellationToken))
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    /// <summary>Reports the diagnostic unless it points at generated code.</summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="diagnostic">The diagnostic to report.</param>
    public static void ReportWrittenCode(this OperationBlockAnalysisContext context, Diagnostic diagnostic)
    {
        if (IsWritten(diagnostic.Location, context.OwningSymbol, context.Options, context.CancellationToken))
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    /// <summary>Reports the diagnostic unless it points at generated code. A diagnostic without a location is reported.</summary>
    /// <param name="context">The analysis context.</param>
    /// <param name="diagnostic">The diagnostic to report.</param>
    public static void ReportWrittenCode(this CompilationAnalysisContext context, Diagnostic diagnostic)
    {
        if (IsWritten(diagnostic.Location, symbol: null, context.Options, context.CancellationToken))
        {
            context.ReportDiagnostic(diagnostic);
        }
    }

    private static bool IsWritten(Location location, ISymbol? symbol, AnalyzerOptions options, CancellationToken cancellationToken)
    {
        if (location.SourceTree is not { } tree)
        {
            return true;
        }

        if (tree.GetLineVisibility(location.SourceSpan.Start, cancellationToken) == LineVisibility.Hidden)
        {
            return false;
        }

        var mapped = location.GetMappedLineSpan();
        return (mapped.HasMappedPath && mapped.Path.EndsWith(".razor", StringComparison.OrdinalIgnoreCase))
            || !(IsGenerated(tree, options, cancellationToken)
                || IsMarkedGenerated(symbol)
                || IsInMarkedDeclaration(location, cancellationToken));
    }

    private static bool IsGenerated(SyntaxTree tree, AnalyzerOptions options, CancellationToken cancellationToken) =>
        options.AnalyzerConfigOptionsProvider.GetOptions(tree).TryGetValue("generated_code", out var value) && bool.TryParse(value, out var isGenerated)
            ? isGenerated
            : GeneratedSource.Is(tree, cancellationToken);

    // A generator that completes a partial member puts the attribute on its own part, which only the symbol shows.
    private static bool IsMarkedGenerated(ISymbol? symbol)
    {
        for (var current = symbol; current is not null and not INamespaceSymbol; current = current.ContainingSymbol)
        {
            if (current.GetAttributes().Any(static attribute => IsGeneratedCodeName(attribute.AttributeClass?.Name)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsInMarkedDeclaration(Location location, CancellationToken cancellationToken) =>
        location.SourceTree!.GetRoot(cancellationToken).FindNode(location.SourceSpan, getInnermostNodeForTie: true)
            .AncestorsAndSelf()
            .OfType<MemberDeclarationSyntax>()
            .SelectMany(static declaration => declaration.AttributeLists)
            .SelectMany(static list => list.Attributes)
            .Any(static attribute => IsGeneratedCodeName((attribute.Name as QualifiedNameSyntax)?.Right.Identifier.ValueText
                ?? (attribute.Name as SimpleNameSyntax)?.Identifier.ValueText));

    private static bool IsGeneratedCodeName(string? name) => name is "GeneratedCodeAttribute" or "GeneratedCode";
}
