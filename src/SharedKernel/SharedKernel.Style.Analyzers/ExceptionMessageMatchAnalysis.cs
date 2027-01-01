using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using SharedKernel.Analyzers;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports production code that decides on the text of an exception message (SKSTYLE037).</summary>
internal static class ExceptionMessageMatchAnalysis
{
    /// <summary>The SKSTYLE037 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.ExceptionMessageMatch,
        title: "Decide on the exception type or its data, not on its message",
        messageFormat: "The text of an exception message changes with the runtime version and the language; decide on the exception type or its data instead",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "An exception message is written for people. A comparison of its text with Contains, StartsWith, EndsWith, Equals, IndexOf, an equality operator or a constant pattern stops matching, without a compile error, when a runtime or library rewords or translates the message. Decide on the exception type, on HResult, or on a typed property, and throw a type of your own where your code has to tell cases apart. Reading, logging and wrapping a message, checking it for null or empty, and equality with a constant field of the same compilation, which names a message that this code throws, are not reported. Comparisons are reported in compilations that reference no test framework.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle037");

    /// <summary>Registers the analysis for the compilation; it reports nothing in one that declares or references a test attribute.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        if (compilation.GetTypeByMetadataName("System.Exception") is not { } exception)
        {
            return;
        }

        var testCode = new Lazy<bool>(() => TestCode.DeclaresTests(compilation));
        context.RegisterOperationAction(
            operationContext =>
            {
                if (Compares(operationContext.Operation, exception) && !testCode.Value)
                {
                    operationContext.ReportWrittenCode(Diagnostic.Create(Rule, operationContext.Operation.Syntax.GetLocation()));
                }
            },
            OperationKind.Invocation,
            OperationKind.Binary,
            OperationKind.IsPattern);
    }

    private static bool Compares(IOperation operation, INamedTypeSymbol exception)
    {
        switch (operation)
        {
            case IInvocationOperation { TargetMethod: { Name: "Contains" or "StartsWith" or "EndsWith" or "Equals" or "IndexOf", ContainingType.SpecialType: SpecialType.System_String } method } invocation:
                var operands = invocation.Arguments.Select(static argument => argument.Value).Append(invocation.Instance).ToArray();
                return operands.Any(operand => IsMessage(operand, exception)) && !(method.Name == "Equals" && operands.Any(NamesMessage));
            case IBinaryOperation { OperatorKind: BinaryOperatorKind.Equals or BinaryOperatorKind.NotEquals } binary:
                return IsMessage(binary.LeftOperand, exception) && IsOtherText(binary.RightOperand) || IsMessage(binary.RightOperand, exception) && IsOtherText(binary.LeftOperand);
            case IIsPatternOperation pattern:
                return IsMessage(pattern.Value, exception)
                    && pattern.Pattern.DescendantsAndSelf().OfType<IConstantPatternOperation>().Any(static constant => constant.Value.ConstantValue.Value is string && !NamesMessage(constant.Value));
            default:
                return false;
        }
    }

    // A comparison with null asks whether there is a message, not what it says.
    private static bool IsOtherText(IOperation operand) => operand.ConstantValue is not { HasValue: true, Value: null } && !NamesMessage(operand);

    // A constant field of this compilation is the one place that holds a message this code throws, so the comparison cannot drift from it.
    private static bool NamesMessage(IOperation? operand)
    {
        while (operand is IConversionOperation conversion)
        {
            operand = conversion.Operand;
        }

        return operand is IFieldReferenceOperation { Field: { IsConst: true, DeclaringSyntaxReferences.IsEmpty: false } };
    }

    private static bool IsMessage(IOperation? operand, INamedTypeSymbol exception)
    {
        while (operand is IConversionOperation or IParenthesizedOperation)
        {
            operand = operand is IConversionOperation conversion ? conversion.Operand : ((IParenthesizedOperation)operand).Operand;
        }

        if (operand is not IPropertyReferenceOperation { Property: { Name: "Message", ContainingType: var owner } })
        {
            return false;
        }

        for (var type = owner; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(type, exception))
            {
                return true;
            }
        }

        return false;
    }
}
