namespace SharedKernel.IO.Tests.Unit;

/// <summary>Records the source cursors queried independently of the files written by the delivery owner.</summary>
internal sealed class SyntheticBatchSource(DeliveryBatch? available)
{
    private readonly List<string?> _cursors = [];

    /// <summary>Gets the sequence of source positions observed by this producer.</summary>
    internal IReadOnlyList<string?> Cursors => _cursors;

    /// <summary>Supplies the same synthetic snapshot whenever the source is consulted.</summary>
    internal Task<DeliveryBatch?> Read(string? cursor, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _cursors.Add(cursor);
        return Task.FromResult(available);
    }
}
