using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Aspire.Analyzers;

/// <summary>Recognizes calls such as <c>WithImage</c> and <c>AddContainer</c>, which take the image tag as an argument.</summary>
internal static class ImageTagArgument
{
    /// <summary>Returns whether the call names a tag, so that a chain can pin an image without <c>WithImageTag</c>.</summary>
    /// <param name="invocation">The call to check.</param>
    /// <param name="model">The semantic model of the call.</param>
    /// <param name="ct">The token that cancels the analysis.</param>
    internal static bool IsPassedBy(InvocationExpressionSyntax invocation, SemanticModel model, CancellationToken ct) =>
        model.GetOperation(invocation, ct) is IInvocationOperation operation
        && operation.Arguments.Any(static argument =>
            argument is { ArgumentKind: ArgumentKind.Explicit, Parameter: { Name: "tag", Type.SpecialType: SpecialType.System_String } }
            && argument.Value.ConstantValue is not { HasValue: true, Value: null });
}
