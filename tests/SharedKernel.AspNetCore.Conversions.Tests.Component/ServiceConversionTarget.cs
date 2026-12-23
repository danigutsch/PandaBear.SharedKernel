using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Conversions.Tests.Component;

/// <summary>A target that the services create, which keeps what it receives.</summary>
internal sealed class ServiceConversionTarget : IConversionTarget
{
    private readonly List<ConversionDelivery> _received = [];

    /// <inheritdoc />
    public string Name => "typed";

    /// <inheritdoc />
    public ConsentCategory Category => ConsentCategory.StrictlyNecessary;

    /// <summary>Gets what the target received.</summary>
    public IReadOnlyList<ConversionDelivery> Received => _received;

    /// <inheritdoc />
    public bool CanSend(ConversionDelivery delivery) => true;

    /// <inheritdoc />
    public Task Send(IReadOnlyList<ConversionDelivery> deliveries, CancellationToken ct)
    {
        _received.AddRange(deliveries);
        return Task.CompletedTask;
    }
}
