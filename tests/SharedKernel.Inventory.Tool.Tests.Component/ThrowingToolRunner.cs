using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A tool runner whose every run fails to start, as a program that cannot be executed does.</summary>
internal sealed class ThrowingToolRunner : IToolRunner
{
    /// <inheritdoc />
    public Task<ToolResult> Run(ToolRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException("cannot start");

    /// <inheritdoc />
    public Task<int> RunAttached(ToolRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException("cannot start");
}
