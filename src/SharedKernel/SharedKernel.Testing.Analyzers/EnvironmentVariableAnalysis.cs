using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Testing.Analyzers;

/// <summary>Reports test code that sets an environment variable outside a disposable type (SKTEST028).</summary>
internal static class EnvironmentVariableAnalysis
{
    /// <summary>The SKTEST028 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        TestingDiagnosticIds.UnrestoredEnvironmentVariable,
        title: "Set an environment variable in a scope that restores it",
        messageFormat: "Set the environment variable in a disposable scope that restores it, such as EnvironmentVariableScope; this call changes it for every later test of the process",
        category: TestingAnalyzer.TestingCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Environment.SetEnvironmentVariable changes the whole test process, so a variable that a test, helper or fixture sets and never restores changes every later test of the module, and a failure then depends on the order of the tests. Set it through SharedKernel.Testing.EnvironmentVariableScope, or in another type that implements IDisposable or IAsyncDisposable and restores the previous value when it is disposed. A member that sets the same variable again in a finally block, and a module initializer, which sets a value for the whole module before the first test, are not reported. Only compilations that reference xUnit are checked.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Testing.Analyzers/README.md#sktest028");

    /// <summary>Registers the analysis for a compilation that references xUnit.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        if (compilation.GetTypeByMetadataName("Xunit.FactAttribute") is null
            || compilation.GetTypeByMetadataName("System.Environment") is not { } environment)
        {
            return;
        }

        var disposable = compilation.GetTypeByMetadataName("System.IDisposable");
        var asyncDisposable = compilation.GetTypeByMetadataName("System.IAsyncDisposable");
        context.RegisterOperationAction(
            operationContext =>
            {
                var invocation = (IInvocationOperation)operationContext.Operation;
                var type = operationContext.ContainingSymbol as INamedTypeSymbol ?? operationContext.ContainingSymbol.ContainingType;
                if (Sets(invocation, environment)
                    && type?.AllInterfaces.Any(candidate =>
                        SymbolEqualityComparer.Default.Equals(candidate, disposable) || SymbolEqualityComparer.Default.Equals(candidate, asyncDisposable)) != true
                    && !IsModuleInitializer(operationContext.ContainingSymbol)
                    && !IsRestored(invocation, environment))
                {
                    operationContext.ReportDiagnostic(Diagnostic.Create(Rule, invocation.Syntax.GetLocation()));
                }
            },
            OperationKind.Invocation);
    }

    private static bool Sets(IInvocationOperation invocation, INamedTypeSymbol environment) =>
        invocation.TargetMethod.Name == "SetEnvironmentVariable" && SymbolEqualityComparer.Default.Equals(invocation.TargetMethod.ContainingType, environment);

    // A module initializer runs once, before the first test, so every test of the module sees the same value.
    private static bool IsModuleInitializer(ISymbol member) =>
        member.GetAttributes().Any(static attribute => attribute.AttributeClass is
        {
            Name: "ModuleInitializerAttribute",
            ContainingNamespace: { Name: "CompilerServices", ContainingNamespace.Name: "Runtime" },
        });

    // A finally block of the same member that sets the same variable restores it, and so does a call that is in a finally block.
    private static bool IsRestored(IInvocationOperation invocation, INamedTypeSymbol environment)
    {
        IOperation root = invocation;
        for (IOperation child = invocation; child.Parent is { } parent; child = parent)
        {
            if (parent is ITryOperation attempt && ReferenceEquals(child, attempt.Finally))
            {
                return true;
            }

            root = parent;
        }

        var name = Name(invocation);
        return name is not null && root.Descendants().OfType<ITryOperation>().Any(attempt =>
            attempt.Finally?.Descendants().OfType<IInvocationOperation>().Any(restore =>
                Sets(restore, environment) && Name(restore)?.IsEquivalentTo(name) == true) == true);
    }

    private static SyntaxNode? Name(IInvocationOperation invocation) =>
        invocation.Arguments.FirstOrDefault(static argument => argument.Parameter?.Ordinal == 0)?.Value.Syntax;
}
