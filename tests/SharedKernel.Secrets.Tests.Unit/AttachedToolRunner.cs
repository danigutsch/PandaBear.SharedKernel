namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>An <see cref="IToolRunner"/> that records the attached run and ends it with an exit code.</summary>
internal sealed class AttachedToolRunner(int exitCode) : IToolRunner
{
    /// <summary>Gets the requests.</summary>
    public List<ToolRequest> Requests { get; } = [];

    /// <inheritdoc />
    public Task<ToolResult> Run(ToolRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public Task<int> RunAttached(ToolRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(exitCode);
    }
}
