using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Domain.Analyzers;

public sealed partial class DomainAnalyzer
{
    private const string ErrorClassSuffix = "Errors";

    private static readonly DiagnosticDescriptor ErrorClassSuffixRule = new(
        DomainDiagnosticIds.ErrorClassSuffix,
        title: "Static classes that only create results should end with Errors",
        messageFormat: "Static class '{0}' only creates results and should end with 'Errors'",
        category: "Naming",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A top-level static class whose public methods all return Result or Result<T> is a catalog of domain errors. The Errors suffix makes each catalog easy to find beside the type it belongs to.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Domain.Analyzers/README.md#skdom004");

    private static void AnalyzeErrorClass(SymbolAnalysisContext context, INamedTypeSymbol result, INamedTypeSymbol genericResult)
    {
        var type = (INamedTypeSymbol)context.Symbol;
        if (!type.IsStatic
            || type.TypeKind != TypeKind.Class
            || type.ContainingType is not null
            || type.Name.EndsWith(ErrorClassSuffix, StringComparison.Ordinal)
            || type.Locations.FirstOrDefault(static location => location.IsInSource) is not { } location)
        {
            return;
        }

        var hasPublicMethod = false;
        foreach (var member in type.GetMembers())
        {
            if (member is not IMethodSymbol { MethodKind: MethodKind.Ordinary, DeclaredAccessibility: Accessibility.Public } method)
            {
                continue;
            }

            if (method.IsExtensionMethod || !IsResult(method.ReturnType, result, genericResult))
            {
                return;
            }

            hasPublicMethod = true;
        }

        if (hasPublicMethod)
        {
            context.ReportDiagnostic(Diagnostic.Create(ErrorClassSuffixRule, location, type.Name));
        }
    }

    private static bool IsResult(ITypeSymbol returnType, INamedTypeSymbol result, INamedTypeSymbol genericResult)
    {
        return SymbolEqualityComparer.Default.Equals(returnType, result)
            || SymbolEqualityComparer.Default.Equals(returnType.OriginalDefinition, genericResult);
    }
}
