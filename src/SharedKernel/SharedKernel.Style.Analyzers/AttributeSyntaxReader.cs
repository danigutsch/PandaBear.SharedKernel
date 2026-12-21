using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reads attributes for the rules that check suppressions and exemptions.</summary>
internal static class AttributeSyntaxReader
{
    /// <summary>
    /// Returns whether an attribute is written with one of the names, with or without the <c>Attribute</c> suffix, or through a
    /// <c>using</c> alias in the same file. Binding every attribute would be wasteful, so the rules bind only these.
    /// </summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="names">The attribute names without the suffix.</param>
    internal static bool MayName(AttributeSyntax attribute, params string[] names)
    {
        var name = attribute.Name switch
        {
            QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
            AliasQualifiedNameSyntax aliasQualified => aliasQualified.Name.Identifier.ValueText,
            SimpleNameSyntax simple => simple.Identifier.ValueText,
            _ => string.Empty,
        };
        return names.Any(candidate => name == candidate || name == candidate + "Attribute")
            || attribute.SyntaxTree.GetRoot().DescendantNodes(static node => node is CompilationUnitSyntax or BaseNamespaceDeclarationSyntax)
                .OfType<UsingDirectiveSyntax>()
                .Any(directive => directive.Alias?.Name.Identifier.ValueText == name);
    }

    /// <summary>Returns the expression of a constructor argument, given by name or by position, or <see langword="null"/> when it is missing.</summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="name">The constructor parameter name.</param>
    /// <param name="ordinal">The constructor parameter position.</param>
    internal static ExpressionSyntax? Argument(AttributeSyntax attribute, string name, int ordinal)
    {
        var arguments = attribute.ArgumentList?.Arguments ?? default;
        var argument = arguments.FirstOrDefault(argument => argument.NameColon?.Name.Identifier.ValueText == name)
            ?? arguments.Where(static argument => argument.NameColon is null && argument.NameEquals is null).ElementAtOrDefault(ordinal);
        return argument?.Expression;
    }

    /// <summary>Returns the expression that an attribute assigns to a property, or <see langword="null"/> when it assigns none.</summary>
    /// <param name="attribute">The attribute.</param>
    /// <param name="name">The property name.</param>
    internal static ExpressionSyntax? Property(AttributeSyntax attribute, string name) =>
        attribute.ArgumentList?.Arguments.FirstOrDefault(argument => argument.NameEquals?.Name.Identifier.ValueText == name)?.Expression;
}
