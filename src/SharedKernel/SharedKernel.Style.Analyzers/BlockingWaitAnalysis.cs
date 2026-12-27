using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;
using SharedKernel.Analyzers;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports production code that blocks a thread on a task (SKSTYLE036).</summary>
internal static class BlockingWaitAnalysis
{
    /// <summary>The SKSTYLE036 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.BlockingWait,
        title: "Await a task instead of blocking on it",
        messageFormat: "{0} blocks the thread until the task completes; await the task instead",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Task.Wait, Task.WaitAll, Task.WaitAny, the Result of a task and GetAwaiter().GetResult() hold a thread until the task completes, and deadlock where the task needs that thread to continue. Await the task and make the caller asynchronous. Calls are reported in compilations that reference no test framework. Not reported: the result of a task that has completed, which is one that the same condition checks with IsCompleted, IsCompletedSuccessfully or a Wait with a time limit, or the task that ContinueWith passes to its function; a Wait, WaitAll or WaitAny with a time limit; and a synchronous member that overrides or implements a member of a type from another assembly, such as Stream.Read or IDisposable.Dispose, which has no asynchronous form.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle036");

    /// <summary>Registers the analysis for the compilation; it reports nothing in one that declares or references a test attribute.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        var types = new TaskTypes(compilation);
        var testCode = new Lazy<bool>(() => DelayAnalysis.DeclaresTests(compilation));
        context.RegisterOperationAction(operationContext => AnalyzeInvocation(operationContext, types, testCode), OperationKind.Invocation);
        context.RegisterOperationAction(operationContext => AnalyzeResult(operationContext, types, testCode), OperationKind.PropertyReference);
    }

    private static void AnalyzeInvocation(OperationAnalysisContext context, TaskTypes types, Lazy<bool> testCode)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        if (method.Name == "GetResult" && IsTaskAwaiter(method.ContainingType))
        {
            if (!CompletedTaskProof.HasCompleted(invocation, CompletedTaskProof.Awaited(invocation.Instance)))
            {
                Report(context, "GetAwaiter().GetResult()", testCode);
            }
        }
        else if (method.Name is "Wait" or "WaitAll" or "WaitAny" && types.IsReferenceTask(method.ContainingType) && !method.Parameters.Any(IsTimeLimit))
        {
            Report(context, "Task." + method.Name, testCode);
        }
    }

    private static void AnalyzeResult(OperationAnalysisContext context, TaskTypes types, Lazy<bool> testCode)
    {
        var reference = (IPropertyReferenceOperation)context.Operation;
        var property = reference.Property;
        if (property.Name != "Result" || !types.HasResult(property.ContainingType) || CompletedTaskProof.HasCompleted(reference, reference.Instance))
        {
            return;
        }

        for (var parent = reference.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is INameOfOperation)
            {
                return;
            }
        }

        Report(context, property.ContainingType.Name + ".Result", testCode);
    }

    private static void Report(OperationAnalysisContext context, string name, Lazy<bool> testCode)
    {
        if (!SynchronousContract.Requires(context.ContainingSymbol)
            && !RuleExemptions.Exempts(Innermost(context), StyleDiagnosticIds.BlockingWait)
            && !testCode.Value)
        {
            context.ReportWrittenCode(Diagnostic.Create(Rule, context.Operation.Syntax.GetLocation(), name));
        }
    }

    // A local function carries its own exemption, which then does not cover the rest of the member around it.
    private static ISymbol Innermost(OperationAnalysisContext context)
    {
        for (var parent = context.Operation.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is ILocalFunctionOperation function)
            {
                return function.Symbol;
            }
        }

        return context.ContainingSymbol;
    }

    // A wait that gives up after a time limit cannot hold its thread for good.
    private static bool IsTimeLimit(IParameterSymbol parameter) =>
        parameter.Type.SpecialType == SpecialType.System_Int32 || parameter.Type is { Name: "TimeSpan", ContainingNamespace.Name: "System" };

    // The awaiters of Task, ValueTask and their ConfigureAwait forms; an await compiles to the same call but is no invocation in source.
    private static bool IsTaskAwaiter(INamedTypeSymbol type) =>
        type is
        {
            Name: "TaskAwaiter" or "ValueTaskAwaiter" or "ConfiguredTaskAwaiter" or "ConfiguredValueTaskAwaiter",
            ContainingNamespace:
            {
                Name: "CompilerServices",
                ContainingNamespace: { Name: "Runtime", ContainingNamespace: { Name: "System", ContainingNamespace.IsGlobalNamespace: true } },
            },
        };
}
