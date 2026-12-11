using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Testing.Analyzers;

/// <summary>Reports an xUnit theory data row that is skipped without a condition, for SKTEST025.</summary>
internal static class DataRowSkipAnalysis
{
    /// <summary>Registers the data row analysis when the compilation references xUnit v3 theory data rows.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Register(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        if (compilation.GetTypeByMetadataName("Xunit.ITheoryDataRow") is not { } dataRow)
        {
            return;
        }

        var rowExtensions = compilation.GetTypeByMetadataName("Xunit.TheoryDataRowBaseExtensions");
        context.RegisterOperationAction(
            operationContext => AnalyzeCreation(operationContext, dataRow),
            OperationKind.ObjectCreation);
        if (rowExtensions is not null)
        {
            context.RegisterOperationAction(
                operationContext => AnalyzeWithSkip(operationContext, rowExtensions),
                OperationKind.Invocation);
        }
    }

    // A data row created with Skip and without SkipUnless or SkipWhen is skipped on every run.
    private static void AnalyzeCreation(OperationAnalysisContext context, INamedTypeSymbol dataRow)
    {
        var creation = (IObjectCreationOperation)context.Operation;
        if (creation.Type is not INamedTypeSymbol type
            || !type.AllInterfaces.Contains(dataRow, SymbolEqualityComparer.Default)
            || !SetsSkip(creation.Initializer)
            || SetsSkipCondition(creation.Initializer))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            UnconditionalSkipAnalysis.Rule,
            creation.Syntax.GetLocation(),
            $"new {type.Name} {{ Skip = ... }}",
            "SkipUnless or SkipWhen"));
    }

    // WithSkip sets only the message; it skips unconditionally unless the row it is called on was created with a condition.
    private static void AnalyzeWithSkip(OperationAnalysisContext context, INamedTypeSymbol rowExtensions)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (invocation.TargetMethod.Name != "WithSkip"
            || !SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingType, rowExtensions)
            || invocation.Arguments.Length != 2
            || !IsSkipReason(invocation.Arguments[1].Value)
            || CreatedRow(invocation.Arguments[0].Value, rowExtensions) is not { } creation
            || SetsSkipCondition(creation.Initializer))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(
            UnconditionalSkipAnalysis.Rule,
            invocation.Syntax.GetLocation(),
            "WithSkip",
            "a row created with SkipUnless or SkipWhen"));
    }

    // Follows a chain of row extension calls back to the row's creation; a row read from a variable or a call can carry a condition.
    private static IObjectCreationOperation? CreatedRow(IOperation operation, INamedTypeSymbol rowExtensions)
    {
        while (true)
        {
            switch (operation)
            {
                case IConversionOperation conversion:
                    operation = conversion.Operand;
                    break;
                case IInvocationOperation { Arguments.Length: > 0 } call when SymbolEqualityComparer.Default.Equals(call.TargetMethod.ContainingType, rowExtensions):
                    operation = call.Arguments[0].Value;
                    break;
                case IObjectCreationOperation creation:
                    return creation;
                default:
                    return null;
            }
        }
    }

    private static bool SetsSkip(IObjectOrCollectionInitializerOperation? initializer) =>
        InitializedProperties(initializer).Any(static assignment => assignment.Name == UnconditionalSkipAnalysis.SkipProperty && IsSkipReason(assignment.Value));

    private static bool SetsSkipCondition(IObjectOrCollectionInitializerOperation? initializer) =>
        InitializedProperties(initializer).Any(static assignment => assignment.Name is UnconditionalSkipAnalysis.SkipUnlessProperty or UnconditionalSkipAnalysis.SkipWhenProperty
            && !(assignment.Value.ConstantValue is { HasValue: true, Value: null }));

    private static IEnumerable<(string Name, IOperation Value)> InitializedProperties(IObjectOrCollectionInitializerOperation? initializer) =>
        initializer is null
            ? []
            : initializer.Initializers
                .OfType<ISimpleAssignmentOperation>()
                .Where(static assignment => assignment.Target is IPropertyReferenceOperation)
                .Select(static assignment => (((IPropertyReferenceOperation)assignment.Target).Property.Name, assignment.Value));

    // Only a constant reason is known to skip; null turns the skip off, and a computed value may be null.
    private static bool IsSkipReason(IOperation value) =>
        value.ConstantValue is { HasValue: true, Value: string };
}
