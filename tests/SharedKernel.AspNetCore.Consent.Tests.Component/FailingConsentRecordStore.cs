namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>A consent record store that throws on every write, with a message that must never reach a log.</summary>
internal sealed class FailingConsentRecordStore : IConsentRecordStore
{
    /// <summary>The message of the failure.</summary>
    public const string Message = "store-secret-connection-string";

    /// <inheritdoc />
    public ValueTask Record(ConsentRecord record, CancellationToken cancellationToken) => throw new InvalidOperationException(Message);
}
