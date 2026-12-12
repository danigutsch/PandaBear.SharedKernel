namespace SharedKernel.Messaging.IntegrationEvents;

/// <summary>
/// Names the envelope format of integration events. This source file is linked into the CloudEvents and Entity Framework Core
/// integration event packages, which write the envelope.
/// </summary>
internal static class IntegrationEventEnvelopeConstants
{
    /// <summary>Envelope specification name.</summary>
    internal const string Spec = "cloudevents";
    /// <summary>Envelope specification version.</summary>
    internal const string SpecVersion = "1.0";
}
