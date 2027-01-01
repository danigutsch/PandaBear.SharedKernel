using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Testing.Analyzers;

public sealed partial class TestingAnalyzer
{
    private static readonly DiagnosticDescriptor DirectDependencyInjectionRule = new(
        TestingDiagnosticIds.DirectDependencyInjection,
        title: "Build the service container of a test in a fixture",
        messageFormat: "Move '{0}' to a fixture or a named helper, so that the test shows only what it checks",
        category: TestingCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Creating a service collection, building a provider and opening a scope are setup. Keep them in a fixture or a named helper. Reading a service is allowed, and so is a test whose subject is a library method on the container or its builder.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Testing.Analyzers/README.md#sktest023");

    private static void RegisterDirectDependencyInjectionAnalysis(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        if (compilation.GetTypeByMetadataName("Xunit.FactAttribute") is null
            && compilation.GetTypeByMetadataName("Xunit.TheoryAttribute") is null)
        {
            return;
        }

        context.RegisterOperationBlockAction(static blockContext =>
        {
            if (blockContext.OwningSymbol is IMethodSymbol { MethodKind: MethodKind.Ordinary } method && IsXunitTestMethod(method))
            {
                AnalyzeDirectDependencyInjection(blockContext);
            }
        });
    }

    private static void AnalyzeDirectDependencyInjection(OperationBlockAnalysisContext context)
    {
        var found = new List<(IOperation Operation, string Name)>();
        foreach (var operation in context.OperationBlocks.SelectMany(static block => block.DescendantsAndSelf()).Where(static operation => !operation.IsImplicit))
        {
            // WHY: a test that calls a library method on the container or its builder checks that method, so the container is its subject.
            if (operation is IInvocationOperation call && ContainerSetup.IsLibraryMethodUnderTest(call.TargetMethod, context.Compilation))
            {
                return;
            }

            if (ContainerSetup.ReportedName(operation, context.Compilation) is { } name)
            {
                found.Add((operation, name));
            }
        }

        foreach (var (operation, name) in found)
        {
            context.ReportDiagnostic(Diagnostic.Create(DirectDependencyInjectionRule, operation.Syntax.GetLocation(), name));
        }
    }
}
