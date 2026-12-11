using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace SharedKernel.Testing.Analyzers;

/// <summary>Reports a finite <c>Thread.Sleep</c> or <c>Task.Delay</c> in a test class (SKTEST026).</summary>
internal static class FixedDurationDelayAnalysis
{
    /// <summary>The SKTEST026 descriptor.</summary>
    internal static readonly DiagnosticDescriptor Rule = new(
        TestingDiagnosticIds.FixedDurationDelay,
        title: "Wait for a condition instead of a fixed delay",
        messageFormat: "{0} waits a fixed time; wait for the condition the test needs instead",
        category: TestingAnalyzer.TestingCategory,
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "A fixed sleep or delay in a test class is either too short on a slow machine, which makes the test flaky, or longer than needed, which makes the suite slow. Wait for the event, task, or state the test depends on, or advance a controlled TimeProvider. Only test classes, which declare xUnit test methods, and the types nested in them are checked, so a test double that simulates a slow dependency is not reported. Infinite waits that end through cancellation, delays driven by a TimeProvider, the interval of a loop that polls for a condition, and the timeout passed to Task.WhenAny are allowed.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Testing.Analyzers/README.md#sktest026");

    /// <summary>Registers the analysis for the compilation.</summary>
    /// <param name="context">The compilation start context.</param>
    /// <remarks>Only test classes in test projects are checked: production code can have a legitimate fixed back-off, and a
    /// test double outside a test class can simulate a slow dependency on purpose.</remarks>
    internal static void Initialize(CompilationStartAnalysisContext context)
    {
        var compilation = context.Compilation;
        if (compilation.GetTypeByMetadataName("Xunit.FactAttribute") is null)
        {
            return;
        }

        var thread = compilation.GetTypeByMetadataName("System.Threading.Thread");
        var task = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
        var timeout = compilation.GetTypeByMetadataName("System.Threading.Timeout");
        var timeProvider = compilation.GetTypeByMetadataName("System.TimeProvider");
        var testClasses = new ConcurrentDictionary<INamedTypeSymbol, bool>(SymbolEqualityComparer.Default);
        context.RegisterOperationAction(
            operationContext => Analyze(operationContext, thread, task, timeout, timeProvider, testClasses),
            OperationKind.Invocation);
    }

    private static void Analyze(
        OperationAnalysisContext context,
        INamedTypeSymbol? thread,
        INamedTypeSymbol? task,
        INamedTypeSymbol? timeout,
        INamedTypeSymbol? timeProvider,
        ConcurrentDictionary<INamedTypeSymbol, bool> testClasses)
    {
        var invocation = (IInvocationOperation)context.Operation;
        var method = invocation.TargetMethod;
        var name = method.Name switch
        {
            "Sleep" when SymbolEqualityComparer.Default.Equals(method.ContainingType, thread) => "Thread.Sleep",
            "Delay" when SymbolEqualityComparer.Default.Equals(method.ContainingType, task) => "Task.Delay",
            _ => null,
        };
        if (name is null
            || method.Parameters.Any(parameter => SymbolEqualityComparer.Default.Equals(parameter.Type, timeProvider))
            || invocation.Arguments.FirstOrDefault(static argument => argument.Parameter?.Ordinal == 0) is not { } duration
            || IsInfinite(duration.Value, timeout)
            || IsTimeout(invocation, task)
            || PollLoop.IsPollInterval(invocation)
            || !IsInTestClass(context.ContainingSymbol, testClasses))
        {
            return;
        }

        context.ReportDiagnostic(Diagnostic.Create(Rule, invocation.Syntax.GetLocation(), name));
    }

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

    // A delay passed to Task.WhenAny bounds the wait for the other tasks: the test waits for a condition and gives up after the
    // delay, which is the replacement this rule asks for.
    private static bool IsTimeout(IInvocationOperation invocation, INamedTypeSymbol? task)
    {
        for (var parent = invocation.Parent; parent is not null; parent = parent.Parent)
        {
            switch (parent)
            {
                case IConversionOperation or IArgumentOperation or IArrayInitializerOperation or IArrayCreationOperation or ICollectionExpressionOperation:
                    continue;
                case IInvocationOperation { TargetMethod.Name: "WhenAny" } whenAny:
                    return SymbolEqualityComparer.Default.Equals(whenAny.TargetMethod.ContainingType, task);
                default:
                    return false;
            }
        }

        return false;
    }

    // A test class declares an xUnit test method itself or inherits one from a base class; a type nested in it belongs to it.
    private static bool IsInTestClass(ISymbol symbol, ConcurrentDictionary<INamedTypeSymbol, bool> testClasses)
    {
        for (var type = symbol as INamedTypeSymbol ?? symbol.ContainingType; type is not null; type = type.ContainingType)
        {
            if (testClasses.GetOrAdd(type, static candidate => DeclaresTests(candidate)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool DeclaresTests(INamedTypeSymbol type)
    {
        for (var current = type; current is not null && current.SpecialType != SpecialType.System_Object; current = current.BaseType)
        {
            if (current.GetMembers().OfType<IMethodSymbol>().Any(XunitTestMethods.IsTest))
            {
                return true;
            }
        }

        return false;
    }
}
