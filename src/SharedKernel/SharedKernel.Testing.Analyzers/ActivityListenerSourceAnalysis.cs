using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Testing.Analyzers;

/// <summary>Reports a test activity listener that selects sources by name instead of by instance (SKTEST010).</summary>
internal static class ActivityListenerSourceAnalysis
{
    /// <summary>The SKTEST010 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        TestingDiagnosticIds.ActivityListenerSourceIdentity,
        "Test activity listeners should filter by source identity",
        "ActivityListener.ShouldListenTo should compare the expected ActivitySource instance by reference instead of matching ActivitySource.Name",
        TestingAnalyzer.TestingCategory, DiagnosticSeverity.Warning, true,
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Testing.Analyzers/README.md#sktest010");

    /// <summary>Analyzes a simple assignment, reporting one to <c>ActivityListener.ShouldListenTo</c> that matches sources by name.</summary>
    /// <param name="context">The context of the assignment operation.</param>
    internal static void Analyze(OperationAnalysisContext context)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is not IPropertyReferenceOperation { Property.Name: "ShouldListenTo" } target
            || target.Property.ContainingType.ToDisplayString() != "System.Diagnostics.ActivityListener")
        {
            return;
        }

        var value = assignment.Value;
        while (value is IConversionOperation conversion)
        {
            value = conversion.Operand;
        }

        if (value is IDelegateCreationOperation creation)
        {
            value = creation.Target;
        }

        if (value is not IAnonymousFunctionOperation lambda || lambda.Symbol.Parameters.Length != 1)
        {
            return;
        }

        foreach (var node in lambda.Body.Descendants())
        {
            if (node is IPropertyReferenceOperation { Property.Name: "Name", Instance: IParameterReferenceOperation parameter } property
                && property.Property.ContainingType.ToDisplayString() == "System.Diagnostics.ActivitySource"
                && SymbolEqualityComparer.Default.Equals(parameter.Parameter, lambda.Symbol.Parameters[0])
                && !ActivitySourceNameMatch.NamesUnreachableSource(property, context.Compilation, context.CancellationToken))
            {
                context.ReportDiagnostic(Diagnostic.Create(Rule, property.Syntax.GetLocation()));
                return;
            }
        }
    }
}
