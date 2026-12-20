using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Groups the rules that make a deliberate exception explain itself (SKSTYLE023 to SKSTYLE026, SKSTYLE029, SKSTYLE033 and
/// SKSTYLE034), the rule against the <c>dynamic</c> type (SKSTYLE027) and the opt-in rule against comments inside bodies (SKSTYLE031), which the style
/// analyzer registers together.
/// </summary>
internal static class JustificationRules
{
    /// <summary>The descriptors of the grouped rules.</summary>
    internal static readonly ImmutableArray<DiagnosticDescriptor> Descriptors =
    [
        EmptyCatchAnalysis.Rule,
        SuppressionJustificationAnalysis.Rule,
        PragmaWarningAnalysis.JustificationRule,
        PragmaWarningAnalysis.UnrestoredRule,
        DynamicTypeAnalysis.Rule,
        RuleExemptionAnalysis.Rule,
        InlineCommentAnalysis.Rule,
        SuppressionConstantAnalysis.Rule,
        RepeatedJustificationAnalysis.Rule,
    ];

    /// <summary>Registers the analysis of every grouped rule for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        EmptyCatchAnalysis.Initialize(context);
        SuppressionJustificationAnalysis.Initialize(context);
        PragmaWarningAnalysis.Initialize(context);
        DynamicTypeAnalysis.Initialize(context);
        RuleExemptionAnalysis.Initialize(context);
        InlineCommentAnalysis.Initialize(context);
        SuppressionConstantAnalysis.Initialize(context);
        RepeatedJustificationAnalysis.Initialize(context);
    }
}
