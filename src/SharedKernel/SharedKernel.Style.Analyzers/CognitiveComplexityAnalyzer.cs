using System.Collections.Immutable;
using System.Globalization;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports routines above the nesting-weighted complexity that the project accepts.</summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class CognitiveComplexityAnalyzer : DiagnosticAnalyzer
{
    private const decimal DefaultThreshold = 15;
    private const string HelpLink = "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle020";

    private static readonly DiagnosticDescriptor Rule = new("SKSTYLE020", "Review complex control flow",
        "Cognitive complexity is {0}, exceeding the configured threshold of {1}", "Maintainability",
        DiagnosticSeverity.Warning, isEnabledByDefault: true, helpLinkUri: HelpLink);

    private static readonly DiagnosticDescriptor InvalidFileRule = new("SKSTYLE020", "Review complex control flow",
        "Invalid code metrics file {0}", "Maintainability",
        DiagnosticSeverity.Warning, isEnabledByDefault: true, customTags: [WellKnownDiagnosticTags.CompilationEnd], helpLinkUri: HelpLink);

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics => [Rule, InvalidFileRule];

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.EnableConcurrentExecution();
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.RegisterCompilationStartAction(Start);
    }

    private static void Start(CompilationStartAnalysisContext context)
    {
        if (ComplexityLimits.AreAbsent(context.Options))
        {
            return;
        }

        ComplexityLimits limits;
        try
        {
            limits = ComplexityLimits.Read(context.Options, context.CancellationToken);
        }
        catch (FormatException exception)
        {
            context.RegisterCompilationEndAction(end => end.ReportWrittenCode(Diagnostic.Create(InvalidFileRule, Location.None, exception.Message)));
            return;
        }

        context.RegisterSyntaxNodeAction(syntaxContext => Analyze(syntaxContext, limits), SyntaxKind.MethodDeclaration, SyntaxKind.ConstructorDeclaration,
            SyntaxKind.DestructorDeclaration, SyntaxKind.OperatorDeclaration, SyntaxKind.ConversionOperatorDeclaration);
    }

    private static void Analyze(SyntaxNodeAnalysisContext context, ComplexityLimits limits)
    {
        var routine = (BaseMethodDeclarationSyntax)context.Node;
        var points = CognitiveComplexity.Measure(routine);
        decimal score = points.Sum(point => point.Cost);
        var threshold = ConfiguredThreshold(context) ?? limits.Target ?? DefaultThreshold;
        if (score <= threshold || context.SemanticModel.GetDeclaredSymbol(routine, context.CancellationToken) is not { } symbol)
        {
            return;
        }

        var accepted = Math.Max(threshold, limits.AllowanceFor(symbol, routine.GetLocation().GetMappedLineSpan().Path) ?? threshold);
        if (score > accepted)
        {
            context.ReportWrittenCode(Diagnostic.Create(Rule, symbol.Locations.FirstOrDefault(), points.Select(point => point.Location),
                properties: null, score, accepted));
        }
    }

    private static decimal? ConfiguredThreshold(SyntaxNodeAnalysisContext context) =>
        context.Options.AnalyzerConfigOptionsProvider.GetOptions(context.Node.SyntaxTree).TryGetValue("dotnet_code_quality.SKSTYLE020.threshold", out var value)
        && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var configured)
            ? configured
            : null;
}
