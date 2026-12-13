using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports a <c>SuppressMessage</c> or <c>UnconditionalSuppressMessage</c> attribute without a real justification (SKSTYLE024).</summary>
internal static class SuppressionJustificationAnalysis
{
    private const string SuppressMessageName = "SuppressMessage";
    private const string UnconditionalSuppressMessageName = "UnconditionalSuppressMessage";
    private const string JustificationArgumentName = "Justification";

    /// <summary>The SKSTYLE024 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.SuppressionJustification,
        title: "Justify a suppressed diagnostic",
        messageFormat: "Give the suppression of '{0}' a Justification that explains it: {1}",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A SuppressMessage or UnconditionalSuppressMessage attribute, including an assembly-level one in GlobalSuppressions.cs, must set Justification to a text that explains why the diagnostic does not apply. A missing, empty, or white-space justification and a configured placeholder such as <Pending> are reported. A constant is read through its value.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle024");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var suppressMessage = context.Compilation.GetTypeByMetadataName("System.Diagnostics.CodeAnalysis.SuppressMessageAttribute");
        var unconditionalSuppressMessage = context.Compilation.GetTypeByMetadataName("System.Diagnostics.CodeAnalysis.UnconditionalSuppressMessageAttribute");
        context.RegisterSyntaxNodeAction(
            syntaxContext => Analyze(syntaxContext, suppressMessage, unconditionalSuppressMessage),
            SyntaxKind.Attribute);
    }

    private static void Analyze(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol? suppressMessage,
        INamedTypeSymbol? unconditionalSuppressMessage)
    {
        var attribute = (AttributeSyntax)context.Node;
        if (!MayNameSuppressionAttribute(attribute)
            || context.SemanticModel.GetSymbolInfo(attribute, context.CancellationToken).Symbol is not IMethodSymbol constructor
            || (!SymbolEqualityComparer.Default.Equals(constructor.ContainingType, suppressMessage)
                && !SymbolEqualityComparer.Default.Equals(constructor.ContainingType, unconditionalSuppressMessage)))
        {
            return;
        }

        var arguments = attribute.ArgumentList?.Arguments ?? default;
        var justification = arguments.FirstOrDefault(static argument => argument.NameEquals?.Name.Identifier.ValueText == JustificationArgumentName);
        var text = justification is null
            ? null
            : context.SemanticModel.GetConstantValue(justification.Expression, context.CancellationToken) is { HasValue: true, Value: string value } ? value : null;
        var policy = JustificationPolicy.For(context.Options.AnalyzerConfigOptionsProvider, context.Node.SyntaxTree);
        if (policy.Reject(text) is not { } rejection)
        {
            return;
        }

        var positional = arguments.Where(static argument => argument.NameEquals is null && argument.NameColon is null).ToArray();
        var checkId = positional.Length > 1
            && context.SemanticModel.GetConstantValue(positional[1].Expression, context.CancellationToken) is { HasValue: true, Value: string id }
            ? id
            : "the diagnostic";
        context.ReportWrittenCode(Diagnostic.Create(Rule, attribute.GetLocation(), checkId, rejection));
    }

    // Binding every attribute would be wasteful; a suppression is named directly or through a using alias in the same file.
    private static bool MayNameSuppressionAttribute(AttributeSyntax attribute)
    {
        var name = attribute.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax aliasQualified => aliasQualified.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => string.Empty,
        };
        if (name is SuppressMessageName or UnconditionalSuppressMessageName
            or SuppressMessageName + "Attribute" or UnconditionalSuppressMessageName + "Attribute")
        {
            return true;
        }

        return attribute.SyntaxTree.GetRoot().DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
            .OfType<UsingDirectiveSyntax>()
            .Any(directive => directive.Alias?.Name.Identifier.ValueText == name);
    }
}
