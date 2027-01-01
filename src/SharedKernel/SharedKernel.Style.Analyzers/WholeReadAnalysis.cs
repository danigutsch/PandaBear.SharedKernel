using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports calls that read a file or a reader whole, without a size limit.</summary>
internal static class WholeReadAnalysis
{
    /// <summary>The rule that whole reads have a size limit.</summary>
    public static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.UnboundedWholeRead,
        title: "Review whole-input reads in size-sensitive code",
        messageFormat: "Review '{0}': enforce an input-size limit during reading or document an already bounded source",
        category: "IO",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Whole-input reads can allocate in proportion to external input. Read through a reader that stops at a limit, such as SharedKernel.IO.BoundedReader.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle011");

    /// <summary>Registers the rule for a compilation.</summary>
    /// <param name="context">The start of the compilation.</param>
    /// <param name="testCode">Whether the compilation holds tests.</param>
    public static void Initialize(CompilationStartAnalysisContext context, Lazy<bool> testCode)
    {
        var file = context.Compilation.GetTypeByMetadataName("System.IO.File");
        var textReader = context.Compilation.GetTypeByMetadataName("System.IO.TextReader");
        var stringReader = context.Compilation.GetTypeByMetadataName("System.IO.StringReader");
        context.RegisterSyntaxNodeAction(syntaxContext => Analyze(syntaxContext, file, textReader, stringReader, testCode), SyntaxKind.InvocationExpression);
    }

    private static void Analyze(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol? file,
        INamedTypeSymbol? textReader,
        INamedTypeSymbol? stringReader,
        Lazy<bool> testCode)
    {
        var invocation = (InvocationExpressionSyntax)context.Node;
        var name = InvokedName(invocation);
        if (name is not ("ReadToEnd" or "ReadToEndAsync" or "ReadAllText" or "ReadAllTextAsync" or "ReadAllBytes" or "ReadAllBytesAsync")
            || context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method)
        {
            return;
        }

        var wholeRead = name is "ReadToEnd" or "ReadToEndAsync"
            ? !SymbolEqualityComparer.Default.Equals(method.ContainingType, stringReader)
                && OverridesTextReader(method, textReader)
                && !FixedSizeSource.IsReadBy(invocation, context)
            : file is { DeclaringSyntaxReferences.IsEmpty: true } && SymbolEqualityComparer.Default.Equals(method.ContainingType, file);

        // WHY: a test reads files and streams that it wrote itself, so their size is known.
        if (wholeRead && !testCode.Value)
        {
            context.ReportWrittenCode(Diagnostic.Create(Rule, invocation.GetLocation(), method.Name));
        }
    }

    private static string? InvokedName(InvocationExpressionSyntax invocation) => invocation.Expression switch
    {
        MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
        MemberBindingExpressionSyntax memberBinding => memberBinding.Name.Identifier.ValueText,
        IdentifierNameSyntax identifierName => identifierName.Identifier.ValueText,
        _ => null
    };

    private static bool OverridesTextReader(IMethodSymbol method, INamedTypeSymbol? textReader)
    {
        if (textReader is not { DeclaringSyntaxReferences.IsEmpty: true })
        {
            return false;
        }

        for (IMethodSymbol? candidate = method; candidate is not null; candidate = candidate.OverriddenMethod)
        {
            if (SymbolEqualityComparer.Default.Equals(candidate.ContainingType, textReader))
            {
                return true;
            }
        }

        return false;
    }
}
