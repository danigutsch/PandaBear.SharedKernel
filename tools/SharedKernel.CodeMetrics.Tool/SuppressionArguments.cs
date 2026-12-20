using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.CodeMetrics.Tool;

/// <summary>
/// Recognizes the arguments of suppressions and exemptions. They name a rule and a reason for the analyzers, and the type works the
/// same without them.
/// </summary>
/// <param name="compilation">The compilation that resolves the attributes.</param>
internal sealed class SuppressionArguments(CSharpCompilation compilation)
{
    private readonly SuppressionAttributes _attributes = new(compilation);

    /// <summary>Returns true when the node is the argument list of a suppression or exemption.</summary>
    /// <param name="node">The node to check.</param>
    /// <returns>True for the arguments of <c>SuppressMessage</c>, <c>UnconditionalSuppressMessage</c> and <c>RuleExemption</c>.</returns>
    public bool Contains(SyntaxNode node)
    {
        if (node is not AttributeArgumentListSyntax { Parent: AttributeSyntax attribute })
        {
            return false;
        }

        var model = compilation.GetSemanticModel(attribute.SyntaxTree);
        return _attributes.IsSuppression(attribute, model, CancellationToken.None)
            || SuppressionAttributes.IsExemption(attribute, model, CancellationToken.None);
    }
}
