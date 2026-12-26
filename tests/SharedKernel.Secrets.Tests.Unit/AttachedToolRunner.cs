namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>An <see cref="IToolRunner"/> that records the attached run and ends it with an exit code.</summary>
internal sealed class AttachedToolRunner(int exitCode) : IToolRunner
{
    /// <summary>Gets the requests.</summary>
    public List<ToolRequest> Requests { get; } = [];

    /// <summary>Gets or sets what happens when the program starts.</summary>
    public Action Started { get; set; } = static () => { };

    /// <inheritdoc />
    public Task<ToolResult> Run(ToolRequest request, CancellationToken cancellationToken) => throw new NotSupportedException();

    /// <inheritdoc />
    public async Task<int> RunAttached(ToolRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        await Task.Yield();
        Started();
        return exitCode;
    }
}
