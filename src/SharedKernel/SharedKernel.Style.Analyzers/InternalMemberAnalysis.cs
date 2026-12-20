using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports members declared <c>internal</c> in a type that other assemblies cannot see.</summary>
internal static class InternalMemberAnalysis
{
    /// <summary>The SKSTYLE032 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.InternalMemberOfInternalType,
        title: "Declare members of internal types public",
        messageFormat: "'{0}' is internal in a type other assemblies cannot see; declare it public",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: false,
        description: "The type already limits who can reach the member, so public marks the type's intended surface and internal adds nothing.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle032");

    /// <summary>Reports the declaration when it narrows a member of a hidden type to internal.</summary>
    /// <param name="context">The syntax node analysis context.</param>
    internal static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var modifiers = context.Node switch
        {
            MemberDeclarationSyntax member => member.Modifiers,
            AccessorDeclarationSyntax accessor => accessor.Modifiers,
            _ => default,
        };
        var index = modifiers.IndexOf(SyntaxKind.InternalKeyword);

        // WHY: protected internal and private protected say more than the containing type does, and an override cannot change its base's accessibility.
        if (index < 0
            || modifiers.Any(SyntaxKind.ProtectedKeyword)
            || modifiers.Any(SyntaxKind.OverrideKeyword)
            || context.Node.FirstAncestorOrSelf<TypeDeclarationSyntax>() is not { } declaration
            || context.SemanticModel.GetDeclaredSymbol(declaration, context.CancellationToken) is not { } type
            || !IsHidden(type))
        {
            return;
        }

        context.ReportWrittenCode(Diagnostic.Create(Rule, modifiers[index].GetLocation(), Name(context.Node)));
    }

    private static bool IsHidden(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            if (current.IsFileLocal || current.DeclaredAccessibility is Accessibility.Private or Accessibility.Internal or Accessibility.ProtectedAndInternal)
            {
                return true;
            }
        }

        return false;
    }

    private static string Name(SyntaxNode node) => node switch
    {
        MethodDeclarationSyntax method => method.Identifier.ValueText,
        ConstructorDeclarationSyntax constructor => constructor.Identifier.ValueText,
        PropertyDeclarationSyntax property => property.Identifier.ValueText,
        EventDeclarationSyntax @event => @event.Identifier.ValueText,
        BaseFieldDeclarationSyntax field => field.Declaration.Variables[0].Identifier.ValueText,
        IndexerDeclarationSyntax => "this[]",
        AccessorDeclarationSyntax accessor => accessor.Keyword.ValueText,
        _ => node.ToString(),
    };
}
