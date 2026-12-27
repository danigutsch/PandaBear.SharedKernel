using System.Runtime.CompilerServices;

namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Handler that echoes each int of the input stream as an invariant-culture string.
/// </summary>
internal sealed class TestDuplexStreamCommandHandler : IStreamRequestHandler<TestDuplexStreamCommand, string>
{
    /// <inheritdoc />
    public async IAsyncEnumerable<string> Handle(
        TestDuplexStreamCommand request,
        [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var item in request.Items.WithCancellation(ct))
        {
            yield return item.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
