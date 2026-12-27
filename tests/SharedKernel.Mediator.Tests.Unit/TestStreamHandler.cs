using System.Runtime.CompilerServices;

namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Handler that yields the single item "item" for TestStreamRequest.
/// </summary>
internal sealed class TestStreamHandler : IStreamRequestHandler<TestStreamRequest, string>
{
    /// <inheritdoc />
    public async IAsyncEnumerable<string> Handle(
        TestStreamRequest request,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await Task.Yield();
        yield return "item";
    }
}
