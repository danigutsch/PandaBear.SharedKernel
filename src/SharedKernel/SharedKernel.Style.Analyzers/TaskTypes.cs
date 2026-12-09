using Microsoft.CodeAnalysis;

namespace SharedKernel.Style.Analyzers;

/// <summary>Resolves the four task types whose elided <see langword="await"/> SKSTYLE021 reports.</summary>
/// <param name="compilation">The compilation whose references define the task types.</param>
internal sealed class TaskTypes(Compilation compilation)
{
    private readonly INamedTypeSymbol? _task = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task");
    private readonly INamedTypeSymbol? _taskOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.Task`1");
    private readonly INamedTypeSymbol? _valueTask = compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask");
    private readonly INamedTypeSymbol? _valueTaskOfT = compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask`1");

    /// <summary>Returns true for <c>Task</c> and <c>Task&lt;T&gt;</c>.</summary>
    public bool IsReferenceTask(ITypeSymbol? type) => Is(type, _task) || Is(type, _taskOfT);

    /// <summary>Returns true for <c>ValueTask</c> and <c>ValueTask&lt;T&gt;</c>.</summary>
    public bool IsValueTask(ITypeSymbol? type) => Is(type, _valueTask) || Is(type, _valueTaskOfT);

    /// <summary>Returns true for any of the four task types.</summary>
    public bool IsAnyTask(ITypeSymbol? type) => IsReferenceTask(type) || IsValueTask(type);

    /// <summary>Returns true for <c>Task&lt;T&gt;</c> and <c>ValueTask&lt;T&gt;</c>, whose awaited value an async method returns.</summary>
    public bool HasResult(ITypeSymbol? type) => Is(type, _taskOfT) || Is(type, _valueTaskOfT);

    /// <summary>Returns true for the non-generic <c>Task</c> and <c>ValueTask</c> types that hold the completed-task factories.</summary>
    public bool IsFactoryType(ITypeSymbol? type) => Is(type, _task) || Is(type, _valueTask);

    private static bool Is(ITypeSymbol? type, INamedTypeSymbol? expected) =>
        expected is not null && SymbolEqualityComparer.Default.Equals(type?.OriginalDefinition, expected);
}
