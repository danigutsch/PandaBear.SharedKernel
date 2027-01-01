using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Aspire.Analyzers;

/// <summary>
/// Reports diagnostics for SharedKernel Aspire conventions.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class AspireAnalyzer : DiagnosticAnalyzer
{
    private const string WithImageTagMethodName = "WithImageTag";
    private const string WithImageSha256MethodName = "WithImageSHA256";
    private const string PublishAsDockerFileMethodName = "PublishAsDockerFile";
    private const string Sha256Prefix = "sha256:";

    private static readonly DiagnosticDescriptor ImageTagAndDigestRule = new(
        AspireDiagnosticIds.ImageTagAndDigest,
        title: "Aspire container images should pin tag and digest together",
        messageFormat: "Aspire container image call '{0}' should pair WithImageTag with WithImageSHA256 using a verified bare 64-character digest without the sha256: prefix",
        category: "Aspire",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Repository Aspire resources must pin both a human-readable image tag and a verified SHA-256 digest. Do not commit placeholder digests or include the sha256: prefix in WithImageSHA256.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Aspire.Analyzers/README.md#skaspire001");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(ImageTagAndDigestRule);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterSyntaxNodeAction(AnalyzeAspireImageInvocation, SyntaxKind.InvocationExpression);
    }

    private static void AnalyzeAspireImageInvocation(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is not InvocationExpressionSyntax invocation)
        {
            return;
        }

        var methodName = InvocationChain.MethodName(invocation);
        if (!IsImagePinMethod(methodName))
        {
            return;
        }

        if (string.Equals(methodName, WithImageTagMethodName, StringComparison.Ordinal)
            && IsInsidePublishAsDockerFileContainerConfiguration(invocation))
        {
            return;
        }

        if (string.Equals(methodName, WithImageSha256MethodName, StringComparison.Ordinal)
            && HasInvalidDigest(context, invocation))
        {
            context.ReportDiagnostic(
                Diagnostic.Create(
                    ImageTagAndDigestRule,
                    invocation.ArgumentList.Arguments.First().GetLocation(),
                    methodName));
            return;
        }

        var chain = InvocationChain.Links(InvocationChain.Outermost(invocation)).ToArray();
        var hasImageTag = chain.Any(candidate => SetsTag(context, candidate));
        var hasImageSha256 = chain.Any(static candidate =>
            string.Equals(InvocationChain.MethodName(candidate), WithImageSha256MethodName, StringComparison.Ordinal));

        if (hasImageTag && hasImageSha256)
        {
            return;
        }

        context.ReportDiagnostic(
            Diagnostic.Create(
                ImageTagAndDigestRule,
                invocation.GetLocation(),
                methodName));
    }

    // WithImage and AddContainer take the tag as an argument, so a chain can pin it without WithImageTag.
    private static bool SetsTag(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        return string.Equals(InvocationChain.MethodName(invocation), WithImageTagMethodName, StringComparison.Ordinal)
            || context.SemanticModel.GetOperation(invocation, context.CancellationToken) is IInvocationOperation operation
                && operation.Arguments.Any(static argument =>
                    argument is { ArgumentKind: ArgumentKind.Explicit, Parameter: { Name: "tag", Type.SpecialType: SpecialType.System_String } }
                    && argument.Value.ConstantValue is not { HasValue: true, Value: null });
    }

    private static bool IsImagePinMethod(string? methodName)
    {
        return string.Equals(methodName, WithImageTagMethodName, StringComparison.Ordinal)
            || string.Equals(methodName, WithImageSha256MethodName, StringComparison.Ordinal);
    }

    private static bool HasInvalidDigest(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        var expression = invocation.ArgumentList.Arguments.FirstOrDefault()?.Expression;
        if (expression is null)
        {
            return false;
        }

        var constantValue = context.SemanticModel.GetConstantValue(expression, context.CancellationToken);
        return constantValue.HasValue
            && (constantValue.Value is not string digest
                || !IsBareSha256Digest(digest));
    }

    private static bool IsBareSha256Digest(string digest)
    {
        return digest.Length == 64
            && !digest.StartsWith(Sha256Prefix, StringComparison.Ordinal)
            && digest.All(static character =>
                character is (>= '0' and <= '9')
                    or (>= 'a' and <= 'f')
                    or (>= 'A' and <= 'F'));
    }

    private static bool IsInsidePublishAsDockerFileContainerConfiguration(InvocationExpressionSyntax invocation)
    {
        var current = invocation.Parent;
        while (current is not null)
        {
            if (current is AnonymousFunctionExpressionSyntax anonymousFunction
                && anonymousFunction.Parent is ArgumentSyntax argument
                && argument.Parent is ArgumentListSyntax argumentList
                && argumentList.Parent is InvocationExpressionSyntax parentInvocation
                && string.Equals(InvocationChain.MethodName(parentInvocation), PublishAsDockerFileMethodName, StringComparison.Ordinal)
                && IsInvokedOnLambdaParameter(invocation, anonymousFunction))
            {
                return true;
            }

            current = current.Parent;
        }

        return false;
    }

    private static bool IsInvokedOnLambdaParameter(InvocationExpressionSyntax invocation, AnonymousFunctionExpressionSyntax anonymousFunction)
    {
        var parameterName = anonymousFunction switch
        {
            SimpleLambdaExpressionSyntax simpleLambda => simpleLambda.Parameter.Identifier.ValueText,
            ParenthesizedLambdaExpressionSyntax parenthesizedLambda when parenthesizedLambda.ParameterList.Parameters.Count == 1 =>
                parenthesizedLambda.ParameterList.Parameters[0].Identifier.ValueText,
            _ => null
        };

        if (parameterName is null
            || invocation.Expression is not MemberAccessExpressionSyntax memberAccess)
        {
            return false;
        }

        return IsRootedAtIdentifier(memberAccess.Expression, parameterName);
    }

    private static bool IsRootedAtIdentifier(ExpressionSyntax expression, string identifier)
    {
        return expression switch
        {
            IdentifierNameSyntax identifierName => string.Equals(identifierName.Identifier.ValueText, identifier, StringComparison.Ordinal),
            InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax memberAccess } => IsRootedAtIdentifier(memberAccess.Expression, identifier),
            _ => false
        };
    }
}
