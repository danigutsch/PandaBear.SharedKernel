using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Results.SourceGenerator;

internal static class ErrorCatalogModelBuilder
{
    private static readonly Dictionary<string, (string Status, string Code)> ResultFactoryMap
        = new Dictionary<string, (string Status, string Code)>(StringComparer.Ordinal)
        {
            ["Invalid"] = ("Invalid", "invalid"),
            ["NotFound"] = ("NotFound", "not_found"),
            ["Unauthorized"] = ("Unauthorized", "unauthorized"),
            ["Forbidden"] = ("Forbidden", "forbidden"),
            ["Conflict"] = ("Conflict", "conflict"),
            ["Error"] = ("Error", "error"),
            ["CriticalError"] = ("CriticalError", "critical_error"),
            ["Unavailable"] = ("Unavailable", "unavailable"),
        };

    private static readonly Dictionary<string, string> InvalidFieldTemplates
        = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Required"] = "{label} is required.",
            ["TooLong"] = "{label} cannot exceed {maxLength} characters.",
            ["TooShort"] = "{label} must be at least {minLength} characters.",
            ["NotDefined"] = "{label} must be a defined selection.",
            ["OutOfRange"] = "{label} must be between {minimum} and {maximum}.",
        };

    public static ImmutableArray<ErrorCatalogEntryModel> Build(
        ClassDeclarationSyntax classDeclaration,
        SemanticModel semanticModel,
        CancellationToken cancellationToken)
    {
        if (semanticModel.GetDeclaredSymbol(classDeclaration, cancellationToken) is not INamedTypeSymbol typeSymbol
            || !typeSymbol.IsStatic)
        {
            return [];
        }

        var entries = ImmutableArray.CreateBuilder<ErrorCatalogEntryModel>();
        foreach (var member in classDeclaration.Members)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (TryBuildEntry(typeSymbol, member, semanticModel, cancellationToken) is { } entry)
            {
                entries.Add(entry);
            }
        }

        return [.. entries.OrderBy(static entry => entry.Identifier, StringComparer.Ordinal)];
    }

    private static ErrorCatalogEntryModel? TryBuildEntry(INamedTypeSymbol providerType, MemberDeclarationSyntax member, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        return member switch
        {
            MethodDeclarationSyntax method => BuildFromMethod(providerType, method, semanticModel, cancellationToken),
            PropertyDeclarationSyntax property => BuildFromProperty(providerType, property, semanticModel, cancellationToken),
            _ => null,
        };
    }

    private static ErrorCatalogEntryModel? BuildFromMethod(INamedTypeSymbol providerType, MethodDeclarationSyntax method, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (semanticModel.GetDeclaredSymbol(method, cancellationToken) is not IMethodSymbol methodSymbol
            || !methodSymbol.IsStatic
            || !HasCatalogMemberAccessibility(methodSymbol)
            || !ReturnsResult(methodSymbol.ReturnType))
        {
            return null;
        }

        var expression = method.ExpressionBody?.Expression;
        if (expression is null && method.Body?.Statements.Count == 1 && method.Body.Statements[0] is ReturnStatementSyntax returnStatement)
        {
            expression = returnStatement.Expression;
        }

        return BuildEntry(providerType, methodSymbol, expression, semanticModel, cancellationToken);
    }

    private static ErrorCatalogEntryModel? BuildFromProperty(INamedTypeSymbol providerType, PropertyDeclarationSyntax property, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (semanticModel.GetDeclaredSymbol(property, cancellationToken) is not IPropertySymbol propertySymbol
            || !propertySymbol.IsStatic
            || !HasCatalogMemberAccessibility(propertySymbol)
            || !ReturnsResult(propertySymbol.Type))
        {
            return null;
        }

        return BuildEntry(providerType, propertySymbol, property.ExpressionBody?.Expression, semanticModel, cancellationToken);
    }

    private static ErrorCatalogEntryModel? BuildEntry(INamedTypeSymbol providerType, ISymbol memberSymbol, ExpressionSyntax? expression, SemanticModel semanticModel, CancellationToken cancellationToken)
    {
        if (expression is not InvocationExpressionSyntax invocation
            || semanticModel.GetSymbolInfo(invocation, cancellationToken).Symbol is not IMethodSymbol invokedMethod)
        {
            return null;
        }

        var detailTemplate = DetailTemplate(invocation, invokedMethod, out var status, out var code);
        if (detailTemplate is null)
        {
            return null;
        }

        var providerTypeName = providerType.ToDisplayString();
        var identifier = CreateIdentifier(providerTypeName, memberSymbol);

        return new ErrorCatalogEntryModel(
            identifier,
            "docs/errors/README.md",
            providerTypeName,
            memberSymbol.Name,
            status,
            code,
            detailTemplate,
            NormalizeSummary(memberSymbol.GetDocumentationCommentXml(cancellationToken: cancellationToken) ?? string.Empty));
    }

    private static string? DetailTemplate(InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod, out string status, out string code)
    {
        if (InvalidFieldTemplates.TryGetValue(invokedMethod.Name, out var template)
            && string.Equals(invokedMethod.ContainingType.ToDisplayString(), "SharedKernel.Results.InvalidField", StringComparison.Ordinal))
        {
            status = "Invalid";
            code = "invalid";
            return RenderInvalidField(template, invocation, invokedMethod);
        }

        if (!IsResultFactory(invokedMethod, out status, out code))
        {
            return null;
        }

        var detailExpression = FindArgumentExpression(invocation, invokedMethod, "detail");
        return detailExpression is null ? null : RenderTemplate(detailExpression);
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

    private static bool ReturnsResult(ITypeSymbol type)
    {
        return type.ToDisplayString() switch
        {
            "SharedKernel.Results.Result" => true,
            var displayName when displayName.StartsWith("SharedKernel.Results.Result<", StringComparison.Ordinal) => true,
            _ => false,
        };
    }

    private static bool HasCatalogMemberAccessibility(ISymbol memberSymbol)
    {
        return memberSymbol.DeclaredAccessibility is Accessibility.Public or Accessibility.Internal;
    }

    private static bool IsResultFactory(IMethodSymbol invokedMethod, out string status, out string code)
    {
        status = string.Empty;
        code = string.Empty;

        var containingType = invokedMethod.ContainingType.ToDisplayString();
        var containingOriginalType = invokedMethod.ContainingType.OriginalDefinition.ToDisplayString();
        if (!string.Equals(containingType, "SharedKernel.Results.Result", StringComparison.Ordinal)
            && !string.Equals(containingOriginalType, "SharedKernel.Results.Result<T>", StringComparison.Ordinal))
        {
            return false;
        }

        if (!ResultFactoryMap.TryGetValue(invokedMethod.Name, out var metadata))
        {
            return false;
        }

        status = metadata.Status;
        code = metadata.Code;
        return true;
    }

    private static ExpressionSyntax? FindArgumentExpression(InvocationExpressionSyntax invocation, IMethodSymbol invokedMethod, string parameterName)
    {
        for (var index = 0; index < invocation.ArgumentList.Arguments.Count; index++)
        {
            var argument = invocation.ArgumentList.Arguments[index];
            if (argument.NameColon?.Name.Identifier.ValueText == parameterName)
            {
                return argument.Expression;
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

    private static string CreateIdentifier(string providerTypeName, ISymbol memberSymbol)
    {
        var raw = providerTypeName + "." + memberSymbol.Name + GetMemberSuffix(memberSymbol);
        var builder = new System.Text.StringBuilder(raw.Length);
        var previousWasSeparator = false;

        foreach (var character in raw)
        {
            if (char.IsLetterOrDigit(character))
            {
                builder.Append(char.ToLowerInvariant(character));
                previousWasSeparator = false;
            }
            else if (!previousWasSeparator)
            {
                builder.Append('-');
                previousWasSeparator = true;
            }
        }

        return builder.ToString().Trim('-');
    }

    private static string GetMemberSuffix(ISymbol memberSymbol)
    {
        if (memberSymbol is not IMethodSymbol methodSymbol)
        {
            return string.Empty;
        }

        if (methodSymbol.Parameters.Length == 0)
        {
            return string.Empty;
        }

        return "-" + string.Join(
            "-",
            methodSymbol.Parameters.Select(static parameter => parameter.Type.Name));
    }

    private static string? NormalizeSummary(string xmlDocumentation)
    {
        if (string.IsNullOrWhiteSpace(xmlDocumentation))
        {
            return null;
        }

        const string summaryStart = "<summary>";
        const string summaryEnd = "</summary>";

        var startIndex = xmlDocumentation.IndexOf(summaryStart, StringComparison.Ordinal);
        var endIndex = xmlDocumentation.IndexOf(summaryEnd, StringComparison.Ordinal);
        if (startIndex < 0 || endIndex <= startIndex)
        {
            return null;
        }

        var summary = xmlDocumentation.Substring(startIndex + summaryStart.Length, endIndex - (startIndex + summaryStart.Length));
        var normalized = string.Join(" ", summary.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(normalized) ? null : normalized;
    }
}
