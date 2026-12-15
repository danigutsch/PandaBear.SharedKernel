namespace SharedKernel.HttpClients.Tests.Unit;

/// <summary>Is a source stream whose every read fails with a given exception.</summary>
/// <param name="failure">The exception that each read throws.</param>
internal sealed class FailingUploadSource(IOException failure) : MemoryStream
{
    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => throw failure;

    /// <inheritdoc />
    public override int Read(Span<byte> buffer) => throw failure;

    /// <inheritdoc />
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) => throw failure;
}
