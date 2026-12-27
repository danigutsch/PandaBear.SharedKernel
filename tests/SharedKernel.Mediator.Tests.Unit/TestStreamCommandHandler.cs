namespace SharedKernel.Mediator.Tests.Unit;

/// <summary>
/// Handler that sums the streamed ints of a TestStreamCommand and returns the total as an invariant-culture string.
/// </summary>
internal sealed class TestStreamCommandHandler : IRequestHandler<TestStreamCommand, string>
{
    /// <inheritdoc />
    public async ValueTask<string> Handle(TestStreamCommand request, CancellationToken ct)
    {
        var count = 0;
        await foreach (var item in request.Items.WithCancellation(ct))
        {
            count += item;
        }

        return count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
