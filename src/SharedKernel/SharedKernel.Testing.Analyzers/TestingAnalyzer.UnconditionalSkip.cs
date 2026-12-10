using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Testing.Analyzers;

public sealed partial class TestingAnalyzer
{
    private const string SkipProperty = "Skip";
    private const string SkipUnlessProperty = "SkipUnless";
    private const string SkipWhenProperty = "SkipWhen";

    private static readonly DiagnosticDescriptor UnconditionalSkipRule = new(
        TestingDiagnosticIds.UnconditionalSkip,
        title: "Skip a test only under a condition",
        messageFormat: "{0} skips the test unconditionally; skip it only under a condition with {1}, or delete or fix the test",
        category: TestingCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A test that is always skipped never runs, so the behavior it describes is no longer checked. Name the condition under which the test cannot run with SkipUnless or SkipWhen on the attribute, or with Assert.SkipUnless or Assert.SkipWhen in the body.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Testing.Analyzers/README.md#sktest025");

    private static void RegisterUnconditionalSkipAnalysis(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        var fact = compilation.GetTypeByMetadataName("Xunit.FactAttribute");
        if (fact is null)
        {
            return;
        }

        var dataInterface = compilation.GetTypeByMetadataName("Xunit.v3.IDataAttribute");
        var legacyData = compilation.GetTypeByMetadataName("Xunit.Sdk.DataAttribute");
        context.RegisterSymbolAction(
            symbolContext => AnalyzeSkipAttributes(symbolContext, fact, dataInterface, legacyData),
            SymbolKind.Method);

        if (compilation.GetTypeByMetadataName("Xunit.Assert") is { } assert)
        {
            context.RegisterOperationAction(
                operationContext => AnalyzeSkipInvocation(operationContext, assert),
                OperationKind.Invocation);
        }

        if (compilation.GetTypeByMetadataName("Xunit.ITheoryDataRow") is { } dataRow)
        {
            var rowExtensions = compilation.GetTypeByMetadataName("Xunit.TheoryDataRowBaseExtensions");
            context.RegisterOperationAction(
                operationContext => AnalyzeDataRowCreation(operationContext, dataRow),
                OperationKind.ObjectCreation);
            if (rowExtensions is not null)
            {
                context.RegisterOperationAction(
                    operationContext => AnalyzeDataRowWithSkip(operationContext, rowExtensions),
                    OperationKind.Invocation);
            }
        }
    }

    private static void AnalyzeSkipAttributes(
        SymbolAnalysisContext context,
        INamedTypeSymbol fact,
        INamedTypeSymbol? dataInterface,
        INamedTypeSymbol? legacyData)
    {
        foreach (var attribute in context.Symbol.GetAttributes())
        {
            if (attribute.AttributeClass is not { } attributeClass
                || !IsSkippableXunitAttribute(attributeClass, fact, dataInterface, legacyData)
                || !IsUnconditionallySkipped(attribute)
                || MaySkipConditionally(attributeClass, context.CancellationToken)
                || attribute.ApplicationSyntaxReference?.GetSyntax(context.CancellationToken) is not { } syntax)
            {
                continue;
            }

            context.ReportDiagnostic(Diagnostic.Create(
                UnconditionalSkipRule,
                syntax.GetLocation(),
                $"[{attributeClass.Name.Replace("Attribute", string.Empty)}(Skip = ...)]",
                "SkipUnless or SkipWhen"));
        }
    }

    private static bool IsSkippableXunitAttribute(INamedTypeSymbol attributeClass, INamedTypeSymbol fact, INamedTypeSymbol? dataInterface, INamedTypeSymbol? legacyData)
    {
        return DerivesFrom(attributeClass, fact)
            || (legacyData is not null && DerivesFrom(attributeClass, legacyData))
            || (dataInterface is not null && attributeClass.AllInterfaces.Contains(dataInterface, SymbolEqualityComparer.Default));
    }

    private static bool IsUnconditionallySkipped(AttributeData attribute)
    {
        var skipped = false;
        foreach (var argument in attribute.NamedArguments)
        {
            if (argument.Value.Kind != TypedConstantKind.Primitive || argument.Value.Value is not string)
            {
                continue;
            }

            if (argument.Key is SkipUnlessProperty or SkipWhenProperty)
            {
                return false;
            }

            skipped |= argument.Key == SkipProperty;
        }

        return skipped;
    }

    // A derived attribute such as [LinuxFact] can set SkipUnless or SkipWhen in its constructor, and a Skip at the usage site then
    // only replaces the message. Constructors declared in this compilation are read; a derived attribute from a referenced
    // assembly hides its constructor body, so it is trusted rather than guessed at.
    private static bool MaySkipConditionally(INamedTypeSymbol attributeClass, CancellationToken cancellationToken)
    {
        for (var type = attributeClass; type is not null && !IsXunitType(type); type = type.BaseType)
        {
            if (type.DeclaringSyntaxReferences.IsEmpty)
            {
                return true;
            }

            var assignsCondition = type.InstanceConstructors
                .SelectMany(static constructor => constructor.DeclaringSyntaxReferences)
                .Select(reference => reference.GetSyntax(cancellationToken))
                .SelectMany(static constructor => constructor.DescendantNodes().OfType<AssignmentExpressionSyntax>())
                .Any(static assignment => assignment.Left is IdentifierNameSyntax { Identifier.ValueText: SkipUnlessProperty or SkipWhenProperty }
                    or MemberAccessExpressionSyntax { Name.Identifier.ValueText: SkipUnlessProperty or SkipWhenProperty });
            if (assignsCondition)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsXunitType(INamedTypeSymbol type) =>
        type.ContainingAssembly?.Name.StartsWith("xunit", StringComparison.OrdinalIgnoreCase) == true;

    // A data row created with Skip and without SkipUnless or SkipWhen is skipped on every run.
    private static void AnalyzeDataRowCreation(OperationAnalysisContext context, INamedTypeSymbol dataRow)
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
            UnconditionalSkipRule,
            creation.Syntax.GetLocation(),
            $"new {type.Name} {{ Skip = ... }}",
            "SkipUnless or SkipWhen"));
    }

    // WithSkip sets only the message; it skips unconditionally unless the row it is called on was created with a condition.
    private static void AnalyzeDataRowWithSkip(OperationAnalysisContext context, INamedTypeSymbol rowExtensions)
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
            UnconditionalSkipRule,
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
        InitializedProperties(initializer).Any(static assignment => assignment.Name == SkipProperty && IsSkipReason(assignment.Value));

    private static bool SetsSkipCondition(IObjectOrCollectionInitializerOperation? initializer) =>
        InitializedProperties(initializer).Any(static assignment => assignment.Name is SkipUnlessProperty or SkipWhenProperty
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

    private static void AnalyzeSkipInvocation(OperationAnalysisContext context, INamedTypeSymbol assert)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (!SymbolEqualityComparer.Default.Equals(method.ContainingType, assert))
        {
            return;
        }

        var unconditional = method.Name switch
        {
            SkipProperty => IsStraightLineTestStatement(invocation, context),
            SkipWhenProperty => HasConstantCondition(invocation, expected: true),
            SkipUnlessProperty => HasConstantCondition(invocation, expected: false),
            _ => false,
        };
        if (unconditional)
        {
            context.ReportDiagnostic(Diagnostic.Create(
                UnconditionalSkipRule,
                invocation.Syntax.GetLocation(),
                $"Assert.{method.Name}",
                "Assert.SkipUnless or Assert.SkipWhen and a real condition"));
        }
    }

    private static bool HasConstantCondition(IInvocationOperation invocation, bool expected) =>
        invocation.Arguments.FirstOrDefault(static argument => argument.Parameter?.Ordinal == 0)?.Value.ConstantValue is { HasValue: true, Value: bool value }
        && value == expected;

    // Assert.Skip runs on every execution when it is a statement of the test body itself and no earlier statement can leave the
    // test first; inside an if, a loop, a switch, a try, or a helper, a condition decides whether it runs.
    private static bool IsStraightLineTestStatement(IInvocationOperation invocation, OperationAnalysisContext context)
    {
        if (invocation.Syntax.Parent is not { } parent
            || context.ContainingSymbol is not IMethodSymbol method
            || !XunitTestMethods.IsTest(method))
        {
            return false;
        }

        if (parent is ArrowExpressionClauseSyntax { Parent: MethodDeclarationSyntax })
        {
            return true;
        }

        return parent is ExpressionStatementSyntax { Parent: BlockSyntax { Parent: MethodDeclarationSyntax } body } statement
            && !body.Statements.TakeWhile(candidate => candidate != statement).Any(LeavesEarly);
    }

    private static bool LeavesEarly(StatementSyntax statement) =>
        statement.DescendantNodesAndSelf(static node => node is not (LambdaExpressionSyntax or AnonymousMethodExpressionSyntax or LocalFunctionStatementSyntax))
            .Any(static node => node is ReturnStatementSyntax or GotoStatementSyntax || node.IsKind(SyntaxKind.YieldBreakStatement));

    private static bool DerivesFrom(INamedTypeSymbol? type, INamedTypeSymbol baseType)
    {
        for (; type is not null; type = type.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(type, baseType))
            {
                return true;
            }
        }

        return false;
    }
}
