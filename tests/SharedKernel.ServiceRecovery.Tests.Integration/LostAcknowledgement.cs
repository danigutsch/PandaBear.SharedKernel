using SharedKernel.Secrets;

namespace SharedKernel.ServiceRecovery.Tests.Integration;

/// <summary>Delivers a real container lifecycle action, then loses its acknowledgement exactly once.</summary>
internal sealed class LostAcknowledgement(string operation, string container) : IToolRunner
{
    private readonly SystemToolRunner _native = new();
    private bool _delivered;

    /// <inheritdoc />
    public async Task<ToolResult> Run(ToolRequest request, CancellationToken cancellationToken)
    {
        var result = await _native.Run(request, cancellationToken);
        if (!_delivered && result.ExitCode == 0 && request.Arguments.SequenceEqual([operation, container]))
        {
            _delivered = true;
            result.Dispose();
            throw new IOException("The test controller lost the native command acknowledgement.");
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<int> RunAttached(ToolRequest request, CancellationToken cancellationToken) => await _native.RunAttached(request, cancellationToken);
}
