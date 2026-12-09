namespace SharedKernel.IO;

/// <summary>A bounded sequence of bytes and the source cursor to commit after its receiver accepts it.</summary>
/// <param name="cursor">Opaque, single-line source position following these bytes.</param>
/// <param name="payload">Exact bytes to retain and deliver.</param>
public sealed class DeliveryBatch(string cursor, ReadOnlyMemory<byte> payload)
{
    /// <summary>Gets the source position after the last byte in the batch.</summary>
    public string Cursor { get; } = cursor;

    /// <summary>Gets the bytes read at the preceding checkpoint.</summary>
    public ReadOnlyMemory<byte> Payload { get; } = payload;
}
