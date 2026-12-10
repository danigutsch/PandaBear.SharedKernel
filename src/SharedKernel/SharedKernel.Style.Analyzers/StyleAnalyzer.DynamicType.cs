using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

public sealed partial class StyleAnalyzer
{
    private const string DynamicKeyword = "dynamic";

    private static readonly DiagnosticDescriptor DynamicTypeRule = new(
        StyleDiagnosticIds.DynamicType,
        title: "Avoid the dynamic type",
        messageFormat: "Replace 'dynamic' with a static type; dynamic binding defers member and overload errors to run time",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "The dynamic type moves binding to run time: a misspelled member or an unexpected overload fails only when the code runs, and the runtime binder needs reflection that trimming and NativeAOT cannot keep. Use a static type, an interface, or a generic method.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle027");

    private static void AnalyzeDynamicType(SyntaxNodeAnalysisContext context)
    {
        var name = (IdentifierNameSyntax)context.Node;
        if (name.Identifier.ValueText == DynamicKeyword
            && context.SemanticModel.GetSymbolInfo(name, context.CancellationToken).Symbol is ITypeSymbol { TypeKind: TypeKind.Dynamic })
        {
            context.ReportDiagnostic(Diagnostic.Create(DynamicTypeRule, name.GetLocation()));
        }
    }
}
