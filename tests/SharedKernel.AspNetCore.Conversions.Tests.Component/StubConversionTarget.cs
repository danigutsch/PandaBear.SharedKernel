using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions.Tests.Component;

/// <summary>A target that keeps what it receives, or fails with a chosen exception.</summary>
/// <param name="name">The name of the target.</param>
/// <param name="failure">What <see cref="Send"/> throws, or <see langword="null"/> to succeed.</param>
internal sealed class StubConversionTarget(string name, Exception? failure = null) : IConversionTarget
{
    private readonly List<ConversionDelivery> _received = [];

    /// <inheritdoc />
    public string Name { get; } = name;

    /// <inheritdoc />
    public ConsentCategory Category => ConsentCategory.StrictlyNecessary;

    /// <summary>Gets what the target received.</summary>
    public IReadOnlyList<ConversionDelivery> Received => _received;

    /// <inheritdoc />
    public bool CanSend(ConversionDelivery delivery) => true;

    /// <inheritdoc />
    public Task Send(IReadOnlyList<ConversionDelivery> deliveries, CancellationToken ct)
    {
        if (failure is not null)
        {
            throw failure;
        }

        _received.AddRange(deliveries);
        return Task.CompletedTask;
    }
}
