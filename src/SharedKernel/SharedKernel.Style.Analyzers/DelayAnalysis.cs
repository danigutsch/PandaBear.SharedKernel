using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Style.Analyzers;

/// <summary>Reports a <c>Task.Delay</c> or <c>Thread.Sleep</c> in production code that no <c>TimeProvider</c> drives (SKSTYLE028).</summary>
internal static class DelayAnalysis
{
    /// <summary>The SKSTYLE028 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        StyleDiagnosticIds.DelayWithoutTimeProvider,
        title: "Drive a delay through TimeProvider",
        messageFormat: "{0} waits on the system clock; await a Task.Delay overload that takes a TimeProvider",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A Task.Delay or Thread.Sleep that takes no TimeProvider waits on the system clock, so a test can only wait as long as the code does. Pass the injected TimeProvider to Task.Delay, and await it instead of blocking in Thread.Sleep. Calls and method groups are reported in compilations that reference no test framework; test code is covered by SKTEST026. Infinite waits that end through cancellation and the Task.Delay overloads that take a TimeProvider are allowed.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle028");

    // A compilation that declares tests is test code; SKTEST026 judges its delays by test class.
    private static readonly ImmutableArray<string> TestAttributes =
    [
        "Xunit.FactAttribute",
        "NUnit.Framework.TestAttribute",
        "Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute",
        "TUnit.Core.TestAttribute",
    ];

    /// <summary>Registers the analysis for the compilation; it reports nothing in one that declares or references a test attribute.</summary>
    /// <param name="context">The compilation start context.</param>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        var task = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
        var thread = compilation.GetTypeByMetadataName("System.Threading.Thread");
        var timeout = compilation.GetTypeByMetadataName("System.Threading.Timeout");
        var timeProvider = compilation.GetTypeByMetadataName("System.TimeProvider");

        // Finding a test attribute searches every referenced assembly, so the search waits for the first delay to report.
        var testCode = new Lazy<bool>(() => DeclaresTests(compilation));
        context.RegisterOperationAction(
            operationContext => AnalyzeInvocation(operationContext, task, thread, timeout, timeProvider, testCode),
            OperationKind.Invocation);
        context.RegisterOperationAction(
            operationContext => AnalyzeMethodReference(operationContext, task, thread, timeProvider, testCode),
            OperationKind.MethodReference);
    }

    /// <summary>Returns whether the compilation declares or references a test attribute, which makes it test code.</summary>
    /// <param name="compilation">The compilation to search, with every assembly it references.</param>
    internal static bool DeclaresTests(Compilation compilation) =>
        TestAttributes.Any(name => !compilation.GetTypesByMetadataName(name).IsEmpty);

    private static void AnalyzeInvocation(
        OperationAnalysisContext context,
        INamedTypeSymbol? task,
        INamedTypeSymbol? thread,
        INamedTypeSymbol? timeout,
        INamedTypeSymbol? timeProvider,
        Lazy<bool> testCode)
    {
        var invocation = (IInvocationOperation)context.Operation;
        if (Name(invocation.TargetMethod, task, thread, timeProvider) is not { } name
            || invocation.Arguments.FirstOrDefault(static argument => argument.Parameter?.Ordinal == 0) is not { } duration
            || IsInfinite(duration.Value, timeout)
            || testCode.Value)
        {
            return;
        }

        context.ReportWrittenCode(Diagnostic.Create(Rule, invocation.Syntax.GetLocation(), name));
    }

    // A method group such as `delay ?? Task.Delay` waits on the system clock wherever the delegate is called.
    private static void AnalyzeMethodReference(
        OperationAnalysisContext context,
        INamedTypeSymbol? task,
        INamedTypeSymbol? thread,
        INamedTypeSymbol? timeProvider,
        Lazy<bool> testCode)
    {
        var reference = (IMethodReferenceOperation)context.Operation;
        if (Name(reference.Method, task, thread, timeProvider) is { } name && !testCode.Value)
        {
            context.ReportWrittenCode(Diagnostic.Create(Rule, reference.Syntax.GetLocation(), name));
        }
    }

    private static string? Name(IMethodSymbol method, INamedTypeSymbol? task, INamedTypeSymbol? thread, INamedTypeSymbol? timeProvider)
    {
        var name = method.Name switch
        {
            "Delay" when SymbolEqualityComparer.Default.Equals(method.ContainingType, task) => "Task.Delay",
            "Sleep" when SymbolEqualityComparer.Default.Equals(method.ContainingType, thread) => "Thread.Sleep",
            _ => null,
        };
        return name is null || method.Parameters.Any(parameter => SymbolEqualityComparer.Default.Equals(parameter.Type, timeProvider))
            ? null
            : name;
    }

    // Timeout.Infinite, -1, and Timeout.InfiniteTimeSpan wait until the token is cancelled, which is no fixed delay.
    private static bool IsInfinite(IOperation duration, INamedTypeSymbol? timeout)
    {
        while (duration is IConversionOperation conversion)
        {
            duration = conversion.Operand;
        }

        return duration.ConstantValue is { HasValue: true, Value: -1 }
            || duration is IFieldReferenceOperation { Field.Name: "InfiniteTimeSpan" } field
                && SymbolEqualityComparer.Default.Equals(field.Field.ContainingType, timeout);
    }
}
