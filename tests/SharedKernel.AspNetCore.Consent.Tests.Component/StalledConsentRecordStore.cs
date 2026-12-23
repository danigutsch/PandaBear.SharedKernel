namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>A consent record store that never answers and ignores cancellation, as a hung connection would.</summary>
internal sealed class StalledConsentRecordStore : IConsentRecordStore
{
    private readonly TaskCompletionSource _never = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    public ValueTask Record(ConsentRecord record, CancellationToken cancellationToken) => new(_never.Task);
}
