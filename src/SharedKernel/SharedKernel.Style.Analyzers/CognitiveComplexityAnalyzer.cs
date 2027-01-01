using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports routines above a consumer-configured nesting-weighted complexity threshold.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CognitiveComplexityAnalyzer : DiagnosticAnalyzer
{
    private static readonly DiagnosticDescriptor Rule = new("SKSTYLE020", "Review complex control flow",
        "Cognitive complexity is {0}, exceeding the configured threshold of {1}", "Maintainability",
        DiagnosticSeverity.Warning, isEnabledByDefault: true,
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle020");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterSyntaxNodeAction(Analyze, SyntaxKind.MethodDeclaration, SyntaxKind.ConstructorDeclaration,
            SyntaxKind.DestructorDeclaration, SyntaxKind.OperatorDeclaration, SyntaxKind.ConversionOperatorDeclaration);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context)
    {
        var options = context.Options.AnalyzerConfigOptionsProvider.GetOptions(context.Node.SyntaxTree);
        var threshold = options.TryGetValue("dotnet_code_quality.SKSTYLE020.threshold", out var value)
            && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var configured) ? configured : 15;
        var routine = (BaseMethodDeclarationSyntax)context.Node;
        var points = CognitiveComplexity.Measure(routine);
        var score = points.Sum(point => point.Cost);
        if (score > threshold)
        {
            var location = context.SemanticModel.GetDeclaredSymbol(routine, context.CancellationToken)?.Locations.FirstOrDefault();
            context.ReportWrittenCode(Diagnostic.Create(Rule, location, points.Select(point => point.Location),
                properties: null, score, threshold));
        }
    }
}
