using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Formatting;
using Microsoft.CodeAnalysis.Rename;
using Microsoft.CodeAnalysis.Text;
using SharedKernel.CodeFixes;
using SharedKernel.Testing.Analyzers;

using static Microsoft.CodeAnalysis.CSharp.SyntaxFactory;

namespace SharedKernel.Testing.CodeFixes;

/// <summary>
/// Provides focused code fixes for supported SharedKernel testing diagnostics.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(TestingCodeFixProvider))]
public sealed partial class TestingCodeFixProvider : CodeFixProvider
{
    private static readonly AllowListedFixAll FixAll = new([]);

    private const string ContainsAssertionName = "Contains";
    private const string EqualAssertionName = "Equal";
    private const string SingleAssertionName = "Single";

    private static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(1);

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds =>
        [TestingDiagnosticIds.TestMethodWarningSuppression, TestingDiagnosticIds.XunitTestMethodNaming, TestingDiagnosticIds.XunitTestMethodRequiredTrait, TestingDiagnosticIds.XunitTestClassHelperMethod, TestingDiagnosticIds.XunitSerialCollectionJustification, TestingDiagnosticIds.XunitAssertionWrapper, TestingDiagnosticIds.XunitTraitConstantUsage, TestingDiagnosticIds.AssertionDelegateInlining, TestingDiagnosticIds.LinqSingleAssertion, TestingDiagnosticIds.ConditionalAssertion, TestingDiagnosticIds.AssertionUserMessageOverload, TestingDiagnosticIds.XunitTestScope, TestingDiagnosticIds.PlaywrightUrlWait, TestingDiagnosticIds.StringWriterNewLine, TestingDiagnosticIds.XunitActMarker];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider()
    {
        return FixAll;
    }

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        var diagnostic = context.Diagnostics.FirstOrDefault();
        if (diagnostic is null)
        {
            return;
        }

        var document = context.Document;
        var syntaxRoot = await document.GetSyntaxRootAsync(context.CancellationToken).ConfigureAwait(false);
        if (syntaxRoot is null)
        {
            return;
        }

        if (await TryRegisterDocumentFix(context, document, diagnostic, syntaxRoot).ConfigureAwait(false))
        {
            return;
        }

        if (diagnostic.Id is TestingDiagnosticIds.LinqSingleAssertion or TestingDiagnosticIds.ConditionalAssertion)
        {
            await RegisterSafeInvocationFix(context, document, diagnostic, syntaxRoot).ConfigureAwait(false);
            return;
        }

        if (string.Equals(diagnostic.Id, TestingDiagnosticIds.AssertionDelegateInlining, StringComparison.Ordinal))
        {
            var invocation = syntaxRoot.FindNode(context.Span).FirstAncestorOrSelf<InvocationExpressionSyntax>();
            var model = await document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
            if (invocation is not null && model is not null
                && AssertionDelegateInlining.TryRewrite(model, invocation, context.CancellationToken, out var declaration, out var replacement)
                && declaration is not null && replacement is not null)
            {
                var tracked = syntaxRoot.TrackNodes(invocation, declaration);
                var updated = tracked.ReplaceNode(tracked.GetCurrentNode(invocation)!, replacement.WithAdditionalAnnotations(Formatter.Annotation));
                updated = updated.RemoveNode(updated.GetCurrentNode(declaration)!, SyntaxRemoveOptions.KeepExteriorTrivia)!;
                context.RegisterCodeFix(CodeAction.Create(
                    "Inline one-use assertion delegate",
                    _ => Task.FromResult(document.WithSyntaxRoot(updated)),
                    equivalenceKey: "InlineAssertionDelegate"), diagnostic);
            }

            return;
        }

        if (string.Equals(diagnostic.Id, TestingDiagnosticIds.TestMethodWarningSuppression, StringComparison.Ordinal))
        {
            RegisterRemovePragmaFix(context, document, diagnostic, syntaxRoot);
            return;
        }

        if (string.Equals(diagnostic.Id, TestingDiagnosticIds.XunitSerialCollectionJustification, StringComparison.Ordinal))
        {
            RegisterSerialJustificationFix(context, document, diagnostic, syntaxRoot);
            return;
        }

        if (string.Equals(diagnostic.Id, TestingDiagnosticIds.XunitAssertionWrapper, StringComparison.Ordinal))
        {
            RegisterXunitAssertionWrapperFix(context, document, diagnostic, syntaxRoot);
            return;
        }

        if (string.Equals(diagnostic.Id, TestingDiagnosticIds.XunitTraitConstantUsage, StringComparison.Ordinal))
        {
            RegisterTraitConstantFix(context, document, diagnostic, syntaxRoot);
            return;
        }

        if (string.Equals(diagnostic.Id, TestingDiagnosticIds.XunitTestClassHelperMethod, StringComparison.Ordinal))
        {
            await RegisterTestHelperExtractionFix(context, document, diagnostic, syntaxRoot).ConfigureAwait(false);
            return;
        }

        // Returns even when no fix is registered; the method-declaration fallthrough would offer to rename the assertion.
        if (string.Equals(diagnostic.Id, TestingDiagnosticIds.AssertionUserMessageOverload, StringComparison.Ordinal))
        {
            await RegisterUserMessageOverloadFix(context, document, diagnostic, syntaxRoot).ConfigureAwait(false);
            return;
        }

        if (syntaxRoot.FindNode(context.Span).FirstAncestorOrSelf<MethodDeclarationSyntax>() is not MethodDeclarationSyntax methodDeclaration)
        {
            return;
        }

        if (string.Equals(diagnostic.Id, TestingDiagnosticIds.XunitTestMethodRequiredTrait, StringComparison.Ordinal))
        {
            RegisterRequiredTraitFix(context, document, diagnostic, methodDeclaration, syntaxRoot);
            return;
        }

        if (string.Equals(diagnostic.Id, TestingDiagnosticIds.XunitTestScope, StringComparison.Ordinal))
        {
            RegisterTestScopeFix(context, document, diagnostic, methodDeclaration, syntaxRoot);
            return;
        }

        var semanticModel = await document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (semanticModel?.GetDeclaredSymbol(methodDeclaration, context.CancellationToken) is not IMethodSymbol methodSymbol)
        {
            return;
        }

        var additionalSegments = diagnostic.Properties.TryGetValue(TestMethodNameSegments.AdditionalSegmentsProperty, out var configuredSegments)
            && configuredSegments is { Length: > 0 }
                ? configuredSegments.Split(',').ToImmutableArray()
                : [];
        var targetName = TryConvertToUnderscoreName(methodSymbol.Name, additionalSegments);
        if (targetName is null
            || string.Equals(targetName, methodSymbol.Name, StringComparison.Ordinal)
            || HasRenameConflict(semanticModel, methodDeclaration, methodSymbol, targetName))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: $"Rename to '{targetName}'",
                createChangedSolution: ct => RenameSymbolAsync(document.Project.Solution, methodSymbol, targetName, ct),
                equivalenceKey: $"RenameXunitTestMethod:{targetName}"),
            diagnostic);
    }

    private static async Task RegisterTestHelperExtractionFix(
        CodeFixContext context,
        Document document,
        Diagnostic diagnostic,
        SyntaxNode syntaxRoot)
    {
        if (syntaxRoot.FindNode(context.Span).FirstAncestorOrSelf<MethodDeclarationSyntax>() is not MethodDeclarationSyntax methodDeclaration
            || methodDeclaration.Parent is not TypeDeclarationSyntax testClass
            || !methodDeclaration.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.StaticKeyword))
            || HasOverloadInTestClass(testClass, methodDeclaration))
        {
            return;
        }

        var semanticModel = await document.GetSemanticModelAsync(context.CancellationToken).ConfigureAwait(false);
        if (semanticModel is null
            || semanticModel.GetDeclaredSymbol(testClass, context.CancellationToken) is not INamedTypeSymbol testClassSymbol
            || semanticModel.GetDeclaredSymbol(methodDeclaration, context.CancellationToken) is not IMethodSymbol methodSymbol
            || methodSymbol.DeclaredAccessibility != Accessibility.Private
            || UsesTestClassMember(semanticModel, methodDeclaration, testClassSymbol, methodSymbol, context.CancellationToken)
            || HasNonRewriteableHelperReference(semanticModel, methodDeclaration, testClass, methodSymbol, context.CancellationToken))
        {
            return;
        }

        var helperClassName = testClass.Identifier.ValueText + "Helpers";
        if (semanticModel.LookupSymbols(testClass.Identifier.SpanStart, name: helperClassName).OfType<INamedTypeSymbol>().Any()
            || HelperFilePathConflicts(document, helperClassName))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: $"Move helper to {helperClassName}",
                createChangedSolution: ct => MoveStaticTestHelperToDocument(document, syntaxRoot, methodDeclaration, helperClassName, ct),
                equivalenceKey: $"MoveStaticTestHelper:{helperClassName}:{methodDeclaration.Identifier.ValueText}"),
            diagnostic);
    }

    [SuppressMessage(
        "MicrosoftCodeAnalysisCorrectness",
        "RS1035:Do not use APIs banned for analyzers",
        Justification = "A code fix runs in the editor or the code-fix runner, never in the compiler. Only the disk shows a file that the project does not compile, and the fix would overwrite it.")]
    private static bool HelperFilePathConflicts(Document document, string helperClassName)
    {
        return GetHelperFilePath(document, helperClassName) is { } helperFilePath
            && (File.Exists(helperFilePath)
                || document.Project.Documents.Any(candidate => string.Equals(candidate.FilePath, helperFilePath, StringComparison.OrdinalIgnoreCase)));
    }

    private static bool HasOverloadInTestClass(TypeDeclarationSyntax testClass, MethodDeclarationSyntax methodDeclaration)
    {
        return testClass.Members
            .OfType<MethodDeclarationSyntax>()
            .Count(candidate => string.Equals(candidate.Identifier.ValueText, methodDeclaration.Identifier.ValueText, StringComparison.Ordinal)) > 1;
    }

    private static bool UsesTestClassMember(
        SemanticModel semanticModel,
        MethodDeclarationSyntax methodDeclaration,
        INamedTypeSymbol testClassSymbol,
        IMethodSymbol methodSymbol,
        CancellationToken ct)
    {
        if (methodDeclaration.DescendantNodes().OfType<ThisExpressionSyntax>().Any()
            || methodDeclaration.DescendantNodes().OfType<BaseExpressionSyntax>().Any())
        {
            return true;
        }

        foreach (var identifier in methodDeclaration.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            ct.ThrowIfCancellationRequested();

            if (semanticModel.GetSymbolInfo(identifier, ct).Symbol is not ISymbol symbol
                || !SymbolEqualityComparer.Default.Equals(symbol.ContainingType, testClassSymbol)
                || SymbolEqualityComparer.Default.Equals(symbol, methodSymbol))
            {
                continue;
            }

            return true;
        }

        return false;
    }

    private static bool HasNonRewriteableHelperReference(
        SemanticModel semanticModel,
        MethodDeclarationSyntax methodDeclaration,
        TypeDeclarationSyntax testClass,
        IMethodSymbol methodSymbol,
        CancellationToken ct)
    {
        foreach (var simpleName in testClass.DescendantNodes().OfType<SimpleNameSyntax>())
        {
            ct.ThrowIfCancellationRequested();

            if (IsCandidateHelperReference(simpleName, methodDeclaration, methodSymbol)
                && IsNonRewriteableHelperReference(semanticModel, simpleName, methodSymbol, ct))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsCandidateHelperReference(
        SimpleNameSyntax simpleName,
        MethodDeclarationSyntax methodDeclaration,
        IMethodSymbol methodSymbol)
    {
        return !methodDeclaration.Span.Contains(simpleName.SpanStart)
            && string.Equals(simpleName.Identifier.ValueText, methodSymbol.Name, StringComparison.Ordinal);
    }

    private static bool IsNonRewriteableHelperReference(
        SemanticModel semanticModel,
        SimpleNameSyntax simpleName,
        IMethodSymbol methodSymbol,
        CancellationToken ct)
    {
        var symbol = semanticModel.GetSymbolInfo(simpleName, ct).Symbol;
        var isNameofReference = IsNameofReference(simpleName);
        var matchesMethod = SymbolEqualityComparer.Default.Equals(symbol, methodSymbol);

        return isNameofReference
            ? matchesMethod
                || (symbol is null && !HasOtherSymbolNamed(semanticModel, simpleName, methodSymbol, ct))
            : (!matchesMethod && IsInvocationName(simpleName))
                || (matchesMethod && !IsRewriteableHelperInvocation(simpleName, methodSymbol, semanticModel, ct));
    }

    private static bool HasOtherSymbolNamed(
        SemanticModel semanticModel,
        SimpleNameSyntax simpleName,
        IMethodSymbol methodSymbol,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        return semanticModel.LookupSymbols(simpleName.SpanStart, name: methodSymbol.Name)
                .Any(candidate => !SymbolEqualityComparer.Default.Equals(candidate, methodSymbol))
            || semanticModel.LookupNamespacesAndTypes(simpleName.SpanStart, name: methodSymbol.Name).Any();
    }

    private static bool IsInvocationName(SimpleNameSyntax simpleName)
    {
        return simpleName.Parent is InvocationExpressionSyntax { Expression: SimpleNameSyntax invocationName }
                && invocationName == simpleName
            || simpleName.Parent is MemberAccessExpressionSyntax
            {
                Name: var memberName,
                Parent: InvocationExpressionSyntax { Expression: MemberAccessExpressionSyntax memberAccessExpression }
            }
                && memberName == simpleName
                && memberAccessExpression.Name == simpleName;
    }

    private static bool IsNameofReference(SimpleNameSyntax simpleName)
    {
        return simpleName.Parent is ArgumentSyntax
        {
            Parent: ArgumentListSyntax
            {
                Parent: InvocationExpressionSyntax
                {
                    Expression: IdentifierNameSyntax { Identifier.ValueText: "nameof" }
                }
            }
        };
    }

    private static bool IsRewriteableHelperInvocation(
        SimpleNameSyntax simpleName,
        IMethodSymbol methodSymbol,
        SemanticModel semanticModel,
        CancellationToken ct)
    {
        return simpleName is IdentifierNameSyntax identifierName
            && identifierName.Parent is InvocationExpressionSyntax { Expression: IdentifierNameSyntax invocationName }
            && invocationName == identifierName
            && SymbolEqualityComparer.Default.Equals(semanticModel.GetSymbolInfo(invocationName, ct).Symbol, methodSymbol);
    }

    private static Task<Solution> MoveStaticTestHelperToDocument(
        Document document,
        SyntaxNode syntaxRoot,
        MethodDeclarationSyntax methodDeclaration,
        string helperClassName,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var methodAnnotation = new SyntaxAnnotation();
        var annotatedRoot = syntaxRoot.ReplaceNode(methodDeclaration, methodDeclaration.WithAdditionalAnnotations(methodAnnotation));
        if (annotatedRoot.GetAnnotatedNodes(methodAnnotation).OfType<MethodDeclarationSyntax>().SingleOrDefault() is not MethodDeclarationSyntax annotatedMethod
            || annotatedMethod.Parent is not TypeDeclarationSyntax annotatedTestClass)
        {
            return Task.FromResult(document.Project.Solution);
        }

        var invocationReplacements = GetHelperInvocations(annotatedRoot, annotatedMethod, annotatedTestClass)
            .ToDictionary(
                invocation => invocation,
                invocation => invocation.WithExpression(
                    MemberAccessExpression(
                        SyntaxKind.SimpleMemberAccessExpression,
                        IdentifierName(helperClassName),
                        IdentifierName(methodDeclaration.Identifier.WithoutTrivia()))).WithTriviaFrom(invocation));
        var updatedRoot = annotatedRoot.ReplaceNodes(invocationReplacements.Keys, (original, _) => invocationReplacements[original]);
        var updatedMethod = updatedRoot.GetAnnotatedNodes(methodAnnotation).OfType<MethodDeclarationSyntax>().SingleOrDefault();
        if (updatedMethod is null)
        {
            return Task.FromResult(document.Project.Solution);
        }

        updatedRoot = updatedRoot.RemoveNode(updatedMethod, SyntaxRemoveOptions.KeepExteriorTrivia) ?? updatedRoot;
        var updatedDocument = document.WithSyntaxRoot(updatedRoot.WithAdditionalAnnotations(Formatter.Annotation));
        var helperSource = CreateHelperDocumentText(methodDeclaration, helperClassName);
        var helperDocumentName = helperClassName + ".cs";
        var helperFilePath = GetHelperFilePath(document, helperClassName);
        var helperDocument = updatedDocument.Project.AddDocument(
            helperDocumentName,
            SourceText.From(helperSource),
            document.Folders,
            helperFilePath);

        return Task.FromResult(helperDocument.Project.Solution);
    }

    private static string? GetHelperFilePath(Document document, string helperClassName)
    {
        return document.FilePath is { Length: > 0 } filePath
            ? Path.Combine(Path.GetDirectoryName(filePath) ?? string.Empty, helperClassName + ".cs")
            : null;
    }

    private static IEnumerable<InvocationExpressionSyntax> GetHelperInvocations(
        SyntaxNode syntaxRoot,
        MethodDeclarationSyntax methodDeclaration,
        TypeDeclarationSyntax testClass)
    {
        return syntaxRoot.DescendantNodes()
            .OfType<InvocationExpressionSyntax>()
            .Where(invocation => invocation.SpanStart >= testClass.SpanStart
                && invocation.Span.End <= testClass.Span.End
                && !methodDeclaration.Span.Contains(invocation.SpanStart)
                && invocation.Expression is IdentifierNameSyntax identifierName
                && string.Equals(identifierName.Identifier.ValueText, methodDeclaration.Identifier.ValueText, StringComparison.Ordinal));
    }

    private static string CreateHelperDocumentText(MethodDeclarationSyntax methodDeclaration, string helperClassName)
    {
        var compilationUnit = methodDeclaration.SyntaxTree.GetCompilationUnitRoot();
        var helperMethod = MakeInternalStatic(methodDeclaration)
            .WithTrailingTrivia(LineFeed);
        var helperClass = ClassDeclaration(helperClassName)
            .AddModifiers(Token(SyntaxKind.InternalKeyword), Token(SyntaxKind.StaticKeyword))
            .AddMembers(helperMethod)
            .NormalizeWhitespace(eol: "\n");
        var header = NormalizeLineEndings(
            string.Concat(compilationUnit.Externs.Select(static externAlias => externAlias.ToFullString()))
            + string.Concat(compilationUnit.Usings.Select(static usingDirective => usingDirective.ToFullString())));
        var namespaceDeclaration = methodDeclaration.FirstAncestorOrSelf<BaseNamespaceDeclarationSyntax>();
        if (namespaceDeclaration is null)
        {
            return header + helperClass + "\n";
        }

        if (namespaceDeclaration is FileScopedNamespaceDeclarationSyntax)
        {
            return header
                + "namespace " + namespaceDeclaration.Name + ";\n\n"
                + helperClass + "\n";
        }

        var blockScopedNamespace = NamespaceDeclaration(namespaceDeclaration.Name.WithoutTrivia())
            .WithMembers(SingletonList<MemberDeclarationSyntax>(helperClass))
            .NormalizeWhitespace(eol: "\n");

        return header + blockScopedNamespace + "\n";
    }

    private static MethodDeclarationSyntax MakeInternalStatic(MethodDeclarationSyntax methodDeclaration)
    {
        var modifiers = methodDeclaration.Modifiers
            .Where(static modifier => !modifier.IsKind(SyntaxKind.PrivateKeyword)
                && !modifier.IsKind(SyntaxKind.PublicKeyword)
                && !modifier.IsKind(SyntaxKind.InternalKeyword)
                && !modifier.IsKind(SyntaxKind.ProtectedKeyword))
            .ToList();
        if (!modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.StaticKeyword)))
        {
            modifiers.Insert(0, Token(SyntaxKind.StaticKeyword));
        }

        modifiers.Insert(0, Token(SyntaxKind.InternalKeyword));

        var leadingTrivia = ParseLeadingTrivia(NormalizeLineEndings(methodDeclaration.GetLeadingTrivia().ToFullString()));

        return methodDeclaration
            .WithModifiers(TokenList(modifiers))
            .WithLeadingTrivia(leadingTrivia);
    }

    private static string NormalizeLineEndings(string text)
    {
        return text
            .Replace("\r\n", "\n")
            .Replace("\r", "\n");
    }

    private static void RegisterTraitConstantFix(
        CodeFixContext context,
        Document document,
        Diagnostic diagnostic,
        SyntaxNode syntaxRoot)
    {
        var replacement = GetNonWhiteSpaceProperty(diagnostic, "Replacement");
        var node = syntaxRoot.FindNode(context.Span);
        if (replacement is not null
            && GetNonWhiteSpaceProperty(diagnostic, "Kind") == "TestScope"
            && node.FirstAncestorOrSelf<AttributeSyntax>() is AttributeSyntax scopeAttribute)
        {
            context.RegisterCodeFix(
                CodeAction.Create(
                    title: $"Use {replacement}",
                    createChangedDocument: _ => UseTypedScopeAttribute(document, syntaxRoot, scopeAttribute, replacement),
                    equivalenceKey: $"UseTypedScope:{replacement}"),
                diagnostic);
            return;
        }

        if (replacement is null
            || node.DescendantNodesAndSelf().OfType<LiteralExpressionSyntax>().FirstOrDefault(candidate => candidate.Span.IntersectsWith(context.Span)) is not LiteralExpressionSyntax literalExpression)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: $"Use {replacement}",
                createChangedDocument: _ => UseTraitConstant(document, syntaxRoot, literalExpression, replacement),
                equivalenceKey: $"UseTraitConstant:{replacement}"),
            diagnostic);
    }

    private static Task<Document> UseTraitConstant(
        Document document,
        SyntaxNode syntaxRoot,
        LiteralExpressionSyntax literalExpression,
        string replacement)
    {
        var replacementExpression = ParseExpression(replacement)
            .WithTriviaFrom(literalExpression)
            .WithAdditionalAnnotations(Formatter.Annotation);
        var updatedRoot = syntaxRoot.ReplaceNode(literalExpression, replacementExpression);

        return Task.FromResult(document.WithSyntaxRoot(updatedRoot));
    }

    private static void RegisterXunitAssertionWrapperFix(
        CodeFixContext context,
        Document document,
        Diagnostic diagnostic,
        SyntaxNode syntaxRoot)
    {
        if (syntaxRoot.FindNode(context.Span).FirstAncestorOrSelf<InvocationExpressionSyntax>() is not { Expression: MemberAccessExpressionSyntax memberAccess })
        {
            return;
        }

        if (!CanRewriteXunitAssertion(memberAccess, out var equivalenceKey))
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Use Should assertion wrapper",
                createChangedDocument: _ => UseShouldAssertionWrapper(document, syntaxRoot, memberAccess),
                equivalenceKey: equivalenceKey),
            diagnostic);
    }

    private static bool CanRewriteXunitAssertion(MemberAccessExpressionSyntax memberAccess, out string equivalenceKey)
    {
        var name = memberAccess.Name.Identifier.ValueText;
        equivalenceKey = $"UseShouldAssertionWrapper:{name}";

        return name switch
        {
            EqualAssertionName => CanRewriteEqualInvocation(memberAccess),
            SingleAssertionName => CanRewriteSingleInvocation(memberAccess),
            "All"
            or ContainsAssertionName
            or "DoesNotContain"
            or "Empty"
            or "False"
            or "InRange"
            or "NotEmpty"
            or "NotEqual"
            or "NotNull"
            or "Null"
            or "Same"
            or "True" => true,
            _ => false,
        };
    }

    private static bool CanRewriteEqualInvocation(MemberAccessExpressionSyntax memberAccess)
    {
        return memberAccess.FirstAncestorOrSelf<InvocationExpressionSyntax>() is { ArgumentList.Arguments: var arguments }
            && (arguments.Count == 2
                || (arguments.Count == 3 && arguments.Any(IsIgnoreCaseArgument)));
    }

    private static bool CanRewriteSingleInvocation(MemberAccessExpressionSyntax memberAccess)
    {
        return memberAccess.FirstAncestorOrSelf<InvocationExpressionSyntax>() is { ArgumentList.Arguments.Count: 1 };
    }

    private static Task<Document> UseShouldAssertionWrapper(
        Document document,
        SyntaxNode syntaxRoot,
        MemberAccessExpressionSyntax memberAccess)
    {
        var invocation = memberAccess.FirstAncestorOrSelf<InvocationExpressionSyntax>();
        if (invocation is null || !TryCreateShouldAssertionInvocation(invocation, memberAccess, out var updatedInvocation))
        {
            return Task.FromResult(document);
        }

        var updatedRoot = syntaxRoot.ReplaceNode(invocation, updatedInvocation);

        return Task.FromResult(document.WithSyntaxRoot(AddAssertionUsing(updatedRoot)));
    }

    private static bool TryCreateShouldAssertionInvocation(
        InvocationExpressionSyntax invocation,
        MemberAccessExpressionSyntax memberAccess,
        out InvocationExpressionSyntax updatedInvocation)
    {
        var arguments = invocation.ArgumentList.Arguments;
        var assertionName = memberAccess.Name.Identifier.ValueText;
        updatedInvocation = invocation;

        return assertionName switch
        {
            "All" when arguments.Count == 2 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldAllSatisfy", [arguments[1]], out updatedInvocation),
            ContainsAssertionName when arguments.Count == 2 && arguments[1].Expression is ParenthesizedLambdaExpressionSyntax or SimpleLambdaExpressionSyntax => TryCreateShouldInvocation(invocation, arguments[0], "ShouldContain", [arguments[1]], out updatedInvocation),
            ContainsAssertionName when arguments.Count == 2 => TryCreateShouldInvocation(invocation, arguments[1], "ShouldContain", [arguments[0]], out updatedInvocation),
            ContainsAssertionName when arguments.Count == 3 => TryCreateShouldInvocation(invocation, arguments[1], "ShouldContain", [arguments[0], arguments[2]], out updatedInvocation),
            "DoesNotContain" when arguments.Count == 2 => TryCreateShouldInvocation(invocation, arguments[1], "ShouldNotContain", [arguments[0]], out updatedInvocation),
            "Empty" when arguments.Count == 1 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldBeEmpty", [], out updatedInvocation),
            EqualAssertionName when arguments.Count == 2 => TryCreateShouldInvocation(invocation, arguments[1], "ShouldBe", [arguments[0]], out updatedInvocation),
            EqualAssertionName when arguments.Count == 3 && TryGetIgnoreCaseComparer(arguments, out var comparerExpression) => TryCreateShouldInvocation(invocation, arguments[1], "ShouldBe", [arguments[0], Argument(ParseExpression(comparerExpression))], out updatedInvocation),
            "False" when arguments.Count == 1 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldBeFalse", [], out updatedInvocation),
            "False" when arguments.Count == 2 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldBeFalse", [arguments[1]], out updatedInvocation),
            "InRange" when arguments.Count == 3 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldBeInRange", [arguments[1], arguments[2]], out updatedInvocation),
            "NotEmpty" when arguments.Count == 1 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldNotBeEmpty", [], out updatedInvocation),
            "NotEqual" when arguments.Count == 2 => TryCreateShouldInvocation(invocation, arguments[1], "ShouldNotBe", [arguments[0]], out updatedInvocation),
            "NotEqual" when arguments.Count == 3 => TryCreateShouldInvocation(invocation, arguments[1], "ShouldNotBe", [arguments[0], arguments[2]], out updatedInvocation),
            "NotNull" when arguments.Count == 1 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldNotBeNull", [], out updatedInvocation),
            "Null" when arguments.Count == 1 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldBeNull", [], out updatedInvocation),
            "Same" when arguments.Count == 2 => TryCreateShouldInvocation(invocation, arguments[1], "ShouldBeSameAs", [arguments[0]], out updatedInvocation),
            "Single" when arguments.Count == 1 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldHaveSingleItem", [], out updatedInvocation),
            "True" when arguments.Count == 1 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldBeTrue", [], out updatedInvocation),
            "True" when arguments.Count == 2 => TryCreateShouldInvocation(invocation, arguments[0], "ShouldBeTrue", [arguments[1]], out updatedInvocation),
            _ => false,
        };
    }

    private static bool TryCreateShouldInvocation(
        InvocationExpressionSyntax originalInvocation,
        ArgumentSyntax receiverArgument,
        string shouldMethodName,
        IEnumerable<ArgumentSyntax> arguments,
        out InvocationExpressionSyntax invocation)
    {
        invocation = InvocationExpression(
                MemberAccessExpression(
                    SyntaxKind.SimpleMemberAccessExpression,
                    CreateShouldReceiver(receiverArgument.Expression),
                    IdentifierName(shouldMethodName)))
            .WithArgumentList(ArgumentList(SeparatedList(arguments.Select(static argument => argument.WithNameColon(null)))))
            .WithTriviaFrom(originalInvocation)
            .WithAdditionalAnnotations(Formatter.Annotation);

        return true;
    }

    private static ExpressionSyntax CreateShouldReceiver(ExpressionSyntax expression)
    {
        var receiver = expression;
        return receiver switch
        {
            IdentifierNameSyntax
            or MemberAccessExpressionSyntax
            or InvocationExpressionSyntax
            or ElementAccessExpressionSyntax
            or ThisExpressionSyntax
            or BaseExpressionSyntax => receiver,
            _ => ParenthesizedExpression(receiver),
        };
    }

    private static SyntaxNode AddAssertionUsing(SyntaxNode syntaxRoot)
    {
        if (syntaxRoot is not CompilationUnitSyntax compilationUnit
            || compilationUnit.Usings.Any(static usingDirective => string.Equals(
                usingDirective.Name?.ToString(),
                "SharedKernel.Testing.Assertions",
                StringComparison.Ordinal)))
        {
            return syntaxRoot;
        }

        var usingDirective = UsingDirective(ParseName("SharedKernel.Testing.Assertions"));
        return compilationUnit.AddUsings(usingDirective)
            .WithAdditionalAnnotations(Formatter.Annotation);
    }

    private static bool TryGetIgnoreCaseComparer(SeparatedSyntaxList<ArgumentSyntax> arguments, out string comparerExpression)
    {
        var ignoreCaseArgument = arguments.FirstOrDefault(IsIgnoreCaseArgument);
        comparerExpression = "System.StringComparer.Ordinal";
        if (ignoreCaseArgument is not { RawKind: not 0 })
        {
            return false;
        }

        comparerExpression = ignoreCaseArgument.Expression switch
        {
            LiteralExpressionSyntax literalExpression when literalExpression.IsKind(SyntaxKind.TrueLiteralExpression) => "System.StringComparer.OrdinalIgnoreCase",
            LiteralExpressionSyntax literalExpression when literalExpression.IsKind(SyntaxKind.FalseLiteralExpression) => "System.StringComparer.Ordinal",
            _ => $"({ignoreCaseArgument.Expression}) ? System.StringComparer.OrdinalIgnoreCase : System.StringComparer.Ordinal",
        };
        return true;
    }

    private static bool IsIgnoreCaseArgument(ArgumentSyntax argument)
    {
        return string.Equals(argument.NameColon?.Name.Identifier.ValueText, "ignoreCase", StringComparison.Ordinal);
    }

    private static void RegisterSerialJustificationFix(
        CodeFixContext context,
        Document document,
        Diagnostic diagnostic,
        SyntaxNode syntaxRoot)
    {
        if (syntaxRoot.FindNode(context.Span).FirstAncestorOrSelf<TypeDeclarationSyntax>() is not TypeDeclarationSyntax typeDeclaration)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Add SerialTestJustification attribute",
                createChangedDocument: ct => AddSerialJustification(document, syntaxRoot, typeDeclaration, ct),
                equivalenceKey: "AddSerialTestJustification"),
            diagnostic);
    }

    private static void RegisterRemovePragmaFix(
        CodeFixContext context,
        Document document,
        Diagnostic diagnostic,
        SyntaxNode syntaxRoot)
    {
        var trivia = syntaxRoot
            .DescendantTrivia(descendIntoTrivia: true)
            .FirstOrDefault(candidate => candidate.Span.IntersectsWith(context.Span) && candidate.GetStructure() is PragmaWarningDirectiveTriviaSyntax);
        if (trivia.RawKind == 0)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: "Remove pragma warning directive",
                createChangedDocument: _ => RemovePragmaDirective(document, syntaxRoot, trivia),
                equivalenceKey: "RemoveTestMethodPragmaWarningDirective"),
            diagnostic);
    }

    private static void RegisterRequiredTraitFix(
        CodeFixContext context,
        Document document,
        Diagnostic diagnostic,
        MethodDeclarationSyntax methodDeclaration,
        SyntaxNode syntaxRoot)
    {
        var requiredTraitName = GetNonWhiteSpaceProperty(diagnostic, "TraitName");
        var requiredTraitValue = GetNonWhiteSpaceProperty(diagnostic, "TraitValue");
        if (requiredTraitName is null || requiredTraitValue is null)
        {
            return;
        }

        context.RegisterCodeFix(
            CodeAction.Create(
                title: $"Add Trait(\"{requiredTraitName}\", \"{requiredTraitValue}\")",
                createChangedDocument: ct => AddRequiredTrait(document, syntaxRoot, methodDeclaration, requiredTraitName, requiredTraitValue, ct),
                equivalenceKey: $"AddRequiredTrait:{requiredTraitName}:{requiredTraitValue}"),
            diagnostic);
    }

    private static string? GetNonWhiteSpaceProperty(Diagnostic diagnostic, string key)
    {
        return diagnostic.Properties.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value
            : null;
    }

    private static Task<Document> AddRequiredTrait(
        Document document,
        SyntaxNode syntaxRoot,
        MethodDeclarationSyntax methodDeclaration,
        string traitName,
        string traitValue,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var traitAttribute = Attribute(ParseName("global::Xunit.Trait"))
            .WithArgumentList(
                AttributeArgumentList(
                    SeparatedList([
                        AttributeArgument(LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(traitName))),
                        AttributeArgument(LiteralExpression(SyntaxKind.StringLiteralExpression, Literal(traitValue))),
                    ])));
        var attributeList = AttributeList(SingletonSeparatedList(traitAttribute))
            .WithTrailingTrivia(ElasticCarriageReturnLineFeed)
            .WithAdditionalAnnotations(Formatter.Annotation);
        var updatedMethod = methodDeclaration.AddAttributeLists(attributeList);
        var updatedRoot = syntaxRoot.ReplaceNode(methodDeclaration, updatedMethod);

        return Task.FromResult(document.WithSyntaxRoot(updatedRoot));
    }

    private static Task<Document> RemovePragmaDirective(
        Document document,
        SyntaxNode syntaxRoot,
        SyntaxTrivia trivia)
    {
        var updatedRoot = syntaxRoot.ReplaceTrivia(trivia, default(SyntaxTrivia));
        return Task.FromResult(document.WithSyntaxRoot(updatedRoot));
    }

    private static Task<Document> AddSerialJustification(
        Document document,
        SyntaxNode syntaxRoot,
        TypeDeclarationSyntax typeDeclaration,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var justificationAttribute = Attribute(ParseName("global::SharedKernel.Testing.SerialTestJustification"))
            .WithArgumentList(
                AttributeArgumentList(
                    SingletonSeparatedList(
                        AttributeArgument(
                            LiteralExpression(
                                SyntaxKind.StringLiteralExpression,
                                Literal("TODO: explain why this collection must run serially."))))));
        var attributeList = AttributeList(SingletonSeparatedList(justificationAttribute))
            .WithTrailingTrivia(ElasticCarriageReturnLineFeed)
            .WithAdditionalAnnotations(Formatter.Annotation);

        var collectionDefinitionIndex = typeDeclaration.AttributeLists.IndexOf(
            typeDeclaration.AttributeLists.FirstOrDefault(attributeList => attributeList.ToString().Contains("CollectionDefinition", StringComparison.Ordinal)));
        if (collectionDefinitionIndex < 0)
        {
            return Task.FromResult(document);
        }

        var collectionDefinitionAttributeList = typeDeclaration.AttributeLists[collectionDefinitionIndex];
        var updatedAttributeList = attributeList.WithLeadingTrivia(collectionDefinitionAttributeList.GetLeadingTrivia());
        var updatedCollectionDefinitionAttributeList = collectionDefinitionAttributeList.WithLeadingTrivia();
        var updatedAttributeLists = typeDeclaration.AttributeLists
            .Replace(collectionDefinitionAttributeList, updatedCollectionDefinitionAttributeList)
            .Insert(collectionDefinitionIndex, updatedAttributeList);
        var updatedType = typeDeclaration.WithAttributeLists(updatedAttributeLists);
        var updatedRoot = syntaxRoot.ReplaceNode(typeDeclaration, updatedType);

        return Task.FromResult(document.WithSyntaxRoot(updatedRoot));
    }

    private static async Task<Solution> RenameSymbolAsync(Solution solution, IMethodSymbol methodSymbol, string targetName, CancellationToken ct)
    {
        return await Renamer.RenameSymbolAsync(solution, methodSymbol, new SymbolRenameOptions(), targetName, ct).ConfigureAwait(false);
    }

    private static bool HasRenameConflict(
        SemanticModel semanticModel,
        MethodDeclarationSyntax methodDeclaration,
        IMethodSymbol methodSymbol,
        string targetName)
    {
        return semanticModel.LookupSymbols(methodDeclaration.Identifier.SpanStart, name: targetName)
            .Any(candidate => !SymbolEqualityComparer.Default.Equals(candidate.OriginalDefinition, methodSymbol.OriginalDefinition));
    }

    private static string? TryConvertToUnderscoreName(string methodName, ImmutableArray<string> additionalSegments)
    {
        if (string.IsNullOrWhiteSpace(methodName))
        {
            return null;
        }

        var wordPattern = WordPattern(additionalSegments);
        var tokens = methodName.Split('_').SelectMany(segment =>
                TestMethodNameSegments.Canonical(segment, additionalSegments) is not null
                    ? new[] { segment }
                    : Regex.Matches(segment, wordPattern, RegexOptions.CultureInvariant, RegexTimeout)
                        .Cast<Match>()
                        .Select(static match => match.Value))
            .ToArray();

        if (tokens.Length < 2)
        {
            return null;
        }

        return string.Join("_", tokens.Select((token, index) => NormalizeToken(token, index, additionalSegments)));
    }

    private static string WordPattern(ImmutableArray<string> additionalSegments)
    {
        var compounds = TestMethodNameSegments.BuiltIn
            .Where(TestMethodNameSegments.IsCompound)
            .Concat(additionalSegments.Where(TestMethodNameSegments.IsCompound))
            .Append("AsyncApi")
            .Distinct(StringComparer.Ordinal)
            .OrderByDescending(static entry => entry.Length)
            .Select(Regex.Escape);

        return string.Join("|", compounds) + "|SKTEST[0-9]+|[A-Z]+[0-9]*(?=$|[A-Z][a-z])|[A-Z]?[a-z0-9]+";
    }

    private static string NormalizeToken(string token, int index, ImmutableArray<string> additionalSegments)
    {
        if (TestMethodNameSegments.Canonical(token, additionalSegments) is { } canonical)
        {
            var spelling = TestMethodNameSegments.IsAcceptedSpelling(token, canonical) ? token : canonical;
            return index == 0 ? char.ToUpperInvariant(spelling[0]) + spelling.Substring(1) : spelling;
        }

        if (token.All(char.IsDigit))
        {
            return token;
        }

        if (index == 0)
        {
            var characters = token.ToCharArray();
            characters[0] = char.ToUpperInvariant(characters[0]);

            for (var i = 1; i < characters.Length; i++)
            {
                characters[i] = char.ToLowerInvariant(characters[i]);
            }

            return new string(characters);
        }

        var lowercaseCharacters = token.ToCharArray();
        for (var i = 0; i < lowercaseCharacters.Length; i++)
        {
            lowercaseCharacters[i] = char.ToLowerInvariant(lowercaseCharacters[i]);
        }

        return new string(lowercaseCharacters);
    }

    private static async Task<bool> TryRegisterDocumentFix(CodeFixContext context, Document document, Diagnostic diagnostic, SyntaxNode syntaxRoot)
    {
        switch (diagnostic.Id)
        {
            case TestingDiagnosticIds.XunitActMarker:
                await RegisterActMarkerFix(context, document, diagnostic, syntaxRoot).ConfigureAwait(false);
                return true;
            case TestingDiagnosticIds.PlaywrightUrlWait:
                await RegisterPlaywrightUrlWaitFix(context, document, diagnostic, syntaxRoot).ConfigureAwait(false);
                return true;
            case TestingDiagnosticIds.StringWriterNewLine:
                await RegisterStringWriterNewLineFix(context, document, diagnostic, syntaxRoot).ConfigureAwait(false);
                return true;
            default:
                return false;
        }
    }
}
