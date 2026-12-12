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
    /// <returns>The template, or <see langword="null"/> when the call has no detail argument.</returns>
    public static string? ForDetailArgument(InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod)
    {
        var detailExpression = FindArgumentExpression(invocation, invokedMethod, "detail");
        return detailExpression is null ? null : RenderTemplate(detailExpression);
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
    /// <returns>The template, or <see langword="null"/> when the call is not an <c>InvalidField</c> factory.</returns>
    public static string? ForInvalidField(InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod)
    {
        return InvalidFieldTemplates.TryGetValue(invokedMethod.Name, out var template)
            && string.Equals(invokedMethod.ContainingType.ToDisplayString(), "SharedKernel.Results.InvalidField", StringComparison.Ordinal)
                ? RenderInvalidField(template, invocation, invokedMethod)
                : null;
    }

    private static string RenderInvalidField(string template, InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod)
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

            builder.Replace("{" + parameter.Name + "}", argument is null ? "{" + parameter.Name + "}" : RenderArgument(argument));
        }

        return builder.ToString();
    }

    private static string RenderArgument(ExpressionSyntax expression)
    {
        return expression switch
        {
            LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.NumericLiteralExpression)
                => Convert.ToString(literal.Token.Value, System.Globalization.CultureInfo.InvariantCulture) ?? literal.Token.Text,
            LiteralExpressionSyntax or InterpolatedStringExpressionSyntax => RenderTemplate(expression),
            _ => "{" + expression + "}",
        };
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

    private static string RenderTemplate(ExpressionSyntax expression)
    {
        return expression switch
        {
            LiteralExpressionSyntax literal when literal.IsKind(SyntaxKind.StringLiteralExpression) => literal.Token.ValueText,
            InterpolatedStringExpressionSyntax interpolated => RenderInterpolatedTemplate(interpolated),
            _ => expression.ToString(),
        };
    }

    private static string RenderInterpolatedTemplate(InterpolatedStringExpressionSyntax interpolated)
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
                    builder.Append('{').Append(interpolation.Expression.ToString());
                    if (interpolation.FormatClause is not null)
                    {
                        builder.Append(':').Append(interpolation.FormatClause.FormatStringToken.ValueText);
                    }
                    builder.Append('}');
                    break;
            }
        }

        return builder.ToString();
    }
}
