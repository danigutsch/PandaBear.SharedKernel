using SharedKernel.Messaging;

namespace SharedKernel.Testing.Messaging;

/// <summary>
/// Envelope publisher that forwards every envelope to the wrapped publisher.
/// </summary>
/// <param name="inner">The publisher that receives the forwarded envelopes.</param>
public sealed class DelegatingEventEnvelopePublisher(IEventEnvelopePublisher inner) : IEventEnvelopePublisher
{
    /// <summary>
    /// Forwards the envelope to the wrapped publisher.
    /// </summary>
    public async ValueTask Publish(EventEnvelope envelope, CancellationToken ct) => await inner.Publish(envelope, ct).ConfigureAwait(false);
}
