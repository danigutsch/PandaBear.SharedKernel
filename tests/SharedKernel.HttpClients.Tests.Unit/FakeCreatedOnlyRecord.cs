namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Is a record that its API cannot update after the create.</summary>
internal sealed class FakeCreatedOnlyRecord(FakeStoredRecord inner) : ICreatedRecord<StoredRecordForm>
{
    /// <inheritdoc />
    public async Task<HttpOutcome> Create(StoredRecordForm request, CancellationToken ct) =>
        await inner.Create(request, ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<HttpOutcome<StoredRecordForm>> ReadStored(StoredRecordForm request, CancellationToken ct) =>
        await inner.ReadStored(request, ct).ConfigureAwait(false);

    /// <inheritdoc />
    public bool AreSame(StoredRecordForm first, StoredRecordForm second) => inner.AreSame(first, second);
}
