using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Results.SourceGenerator;

/// <summary>Renders the detail of a result factory call as a template that names the values known only at run time.</summary>
internal static class ErrorDetailTemplate
{
    private static readonly Dictionary<string, string> InvalidFieldTemplates
        = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Required"] = "{label} is required.",
            ["TooLong"] = "{label} cannot exceed {maxLength} characters.",
            ["TooShort"] = "{label} must be at least {minLength} characters.",
            ["NotDefined"] = "{label} must be a defined selection.",
            ["OutOfRange"] = "{label} must be between {minimum} and {maximum}.",
        };

    /// <summary>Renders the <c>detail</c> argument of a result factory call.</summary>
    /// <param name="invocation">The factory call.</param>
    /// <param name="invokedMethod">The called factory.</param>
    /// <param name="semanticModel">The semantic model that evaluates a constant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The template, or <see langword="null"/> when the call has no detail argument.</returns>
    public static string? ForDetailArgument(InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        var detailExpression = FindArgumentExpression(invocation, invokedMethod, "detail");
        return detailExpression is null ? null : Render(detailExpression, semanticModel, cancellationToken);
    }

    /// <summary>Renders the <c>code</c> argument of a result factory call.</summary>
    /// <param name="invocation">The factory call.</param>
    /// <param name="invokedMethod">The called factory.</param>
    /// <param name="semanticModel">The semantic model that evaluates a constant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The constant code, the named run-time expression, or <see langword="null"/> when the call passes no code.</returns>
    public static string? ForCodeArgument(InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        var codeExpression = FindArgumentExpression(invocation, invokedMethod, "code");
        if (codeExpression is null)
        {
            return null;
        }

        return semanticModel.GetConstantValue(codeExpression, cancellationToken) is { HasValue: true, Value: string code }
            ? code
            : "{" + codeExpression + "}";
    }

    /// <summary>Renders the message of an <c>InvalidField</c> factory call.</summary>
    /// <param name="invocation">The factory call.</param>
    /// <param name="invokedMethod">The called factory.</param>
    /// <param name="semanticModel">The semantic model that evaluates a constant.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The template, or <see langword="null"/> when the call is not an <c>InvalidField</c> factory.</returns>
    public static string? ForInvalidField(InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        return InvalidFieldTemplates.TryGetValue(invokedMethod.Name, out var template)
            && string.Equals(invokedMethod.ContainingType.ToDisplayString(), "SharedKernel.Results.InvalidField", StringComparison.Ordinal)
                ? RenderInvalidField(template, invocation, invokedMethod, semanticModel, cancellationToken)
                : null;
    }

    private static string RenderInvalidField(
        string template, InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        var builder = new System.Text.StringBuilder(template);
        foreach (var parameter in invokedMethod.Parameters)
        {
            var argument = FindArgumentExpression(invocation, invokedMethod, parameter.Name);
            if (string.Equals(parameter.Name, "label", StringComparison.Ordinal)
                && (argument is null || argument.IsKind(SyntaxKind.NullLiteralExpression)))
            {
                argument = FindArgumentExpression(invocation, invokedMethod, "field");
            }

            builder.Replace("{" + parameter.Name + "}", argument is null ? "{" + parameter.Name + "}" : Render(argument, semanticModel, cancellationToken));
        }

        return builder.ToString();
    }

    private static string Render(ExpressionSyntax expression, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        return ConstantText(expression, null, semanticModel, cancellationToken)
            ?? (expression is InterpolatedStringExpressionSyntax interpolated
                ? RenderInterpolatedTemplate(interpolated, semanticModel, cancellationToken)
                : "{" + expression.ToString() + "}");
    }

    private static ExpressionSyntax? FindArgumentExpression(InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod, string parameterName)
    {
        for (var index = 0; index < invocation.ArgumentList.Arguments.Count; index++)
        {
            var argument = invocation.ArgumentList.Arguments[index];
            if (argument.NameColon is { } name)
            {
                if (string.Equals(name.Name.Identifier.ValueText, parameterName, StringComparison.Ordinal))
                {
                    return argument.Expression;
                }

                continue;
            }

            if (index < invokedMethod.Parameters.Length && string.Equals(invokedMethod.Parameters[index].Name, parameterName, StringComparison.Ordinal))
            {
                return argument.Expression;
            }
        }

        return null;
    }

    private static string RenderInterpolatedTemplate(InterpolatedStringExpressionSyntax interpolated, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        var builder = new System.Text.StringBuilder();

        foreach (var content in interpolated.Contents)
        {
            switch (content)
            {
                case InterpolatedStringTextSyntax text:
                    builder.Append(text.TextToken.ValueText);
                    break;
                case InterpolationSyntax interpolation:
                    builder.Append(RenderInterpolation(interpolation, semanticModel, cancellationToken));
                    break;
            }
        }

        return builder.ToString();
    }

    private static string RenderInterpolation(InterpolationSyntax interpolation, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        var format = interpolation.FormatClause?.FormatStringToken.ValueText;
        return ConstantText(interpolation.Expression, format, semanticModel, cancellationToken)
            ?? "{" + interpolation.Expression.ToString() + (format is null ? string.Empty : ":" + format) + "}";
    }

    /// <summary>Gets the text of a constant, or <see langword="null"/> for a run-time value and for an enum member, whose constant is only its number.</summary>
    private static string? ConstantText(ExpressionSyntax expression, string? format, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (semanticModel.GetConstantValue(expression, cancellationToken) is not { HasValue: true, Value: { } value }
            || semanticModel.GetTypeInfo(expression, cancellationToken).Type is { TypeKind: TypeKind.Enum })
        {
            return null;
        }

        return value is IFormattable formattable
            ? formattable.ToString(format, CultureInfo.InvariantCulture)
            : value.ToString();
    }
}
