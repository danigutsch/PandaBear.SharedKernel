using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Analyzers;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports a documented member that throws an exception its documentation does not list (SKSTYLE018).</summary>
internal static class ExceptionDocumentationAnalysis
{
    /// <summary>The SKSTYLE018 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.UndocumentedThrownException,
        title: "Documented members should list the exceptions they throw",
        messageFormat: "{0} '{1}' throws {2} without documenting it with an <exception> tag",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A non-private method, constructor, or operator that has an XML documentation comment must list every exception it throws directly, including exceptions thrown by static Exception.ThrowIf helpers such as ArgumentNullException.ThrowIfNull. An exception tag naming the thrown type or a base type satisfies the rule. Throws handled by an enclosing catch, rethrows, throws inside lambdas and local functions, overrides, explicit interface implementations, members documented with inheritdoc, benchmarks, helpers that only their own test or benchmark project can call, and generated code are not checked. Members without any documentation comment are covered by CS1591 and SKSTYLE017.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle018");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var withoutCallers = new Lazy<bool>(() => TestCode.DeclaresTests(context.Compilation) || BenchmarkCode.DeclaresBenchmarks(context.Compilation));
        context.RegisterOperationBlockAction(blockContext => Analyze(blockContext, withoutCallers));
    }

    private static void Analyze(OperationBlockAnalysisContext context, Lazy<bool> withoutCallers)
    {
        if (context.OwningSymbol is not IMethodSymbol { MethodKind: MethodKind.Ordinary or MethodKind.Constructor or MethodKind.UserDefinedOperator or MethodKind.Conversion, IsOverride: false, ExplicitInterfaceImplementations.Length: 0 } method
            || !StyleAnalyzer.IsNonPrivate(method)
            || method.Locations.FirstOrDefault(static location => location.IsInSource) is not { } location)
        {
            return;
        }

        var documentation = method.DeclaringSyntaxReferences
            .SelectMany(reference => reference.GetSyntax(context.CancellationToken).GetLeadingTrivia())
            .Select(static trivia => trivia.GetStructure())
            .OfType<DocumentationCommentTriviaSyntax>()
            .ToList();
        if (documentation.Count == 0 || documentation.Any(HasInheritDoc))
        {
            return;
        }

        var thrown = new List<INamedTypeSymbol>();
        foreach (var block in context.OperationBlocks)
        {
            ThrownExceptions.Collect(block, thrown);
        }

        // WHY: a helper that only its own test or benchmark project can call fails the run, and no caller handles that.
        if (thrown.Count == 0
            || (!StyleAnalyzer.IsVisibleOutsideAssembly(method) && withoutCallers.Value)
            || BenchmarkCode.Contains(method))
        {
            return;
        }

        if (context.OperationBlocks[0].SemanticModel is not { } semanticModel)
        {
            return;
        }

        var documented = ResolveDocumentedExceptions(semanticModel, documentation);
        var reported = new HashSet<INamedTypeSymbol>(SymbolEqualityComparer.Default);
        foreach (var type in thrown)
        {
            if (documented.Any(candidate => ThrownExceptions.DerivesFromOrEquals(type, candidate)) || !reported.Add(type))
            {
                continue;
            }

            var name = method.MethodKind == MethodKind.Constructor ? method.ContainingType.Name : method.Name;
            context.ReportWrittenCode(Diagnostic.Create(Rule, location, StyleAnalyzer.DescribeKind(method), name, type.Name));
        }
    }

    private static bool HasInheritDoc(DocumentationCommentTriviaSyntax documentation)
    {
        return documentation.DescendantNodes().Any(static node => node is XmlEmptyElementSyntax { Name.LocalName.ValueText: "inheritdoc" }
            or XmlElementSyntax { StartTag.Name.LocalName.ValueText: "inheritdoc" });
    }

    private static List<INamedTypeSymbol> ResolveDocumentedExceptions(SemanticModel semanticModel, List<DocumentationCommentTriviaSyntax> documentation)
    {
        var documented = new List<INamedTypeSymbol>();
        foreach (var crefAttribute in documentation.SelectMany(static comment => comment.DescendantNodes()).OfType<XmlCrefAttributeSyntax>())
        {
            var isException = crefAttribute.Parent is XmlElementStartTagSyntax { Name.LocalName.ValueText: "exception" }
                or XmlEmptyElementSyntax { Name.LocalName.ValueText: "exception" };
            if (isException
                && crefAttribute.SyntaxTree == semanticModel.SyntaxTree
                && semanticModel.GetSymbolInfo(crefAttribute.Cref).Symbol is INamedTypeSymbol type)
            {
                documented.Add(type);
            }
        }

        return documented;
    }
}
