namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A standard input that keeps every buffer it was asked to fill, so that a test can see whether they were overwritten.</summary>
/// <param name="content">The content.</param>
internal sealed class BufferKeepingStream(byte[] content) : MemoryStream
{
    private int _position;

    /// <summary>Gets the filled parts of the buffers.</summary>
    public List<Memory<byte>> Filled { get; } = [];

    /// <summary>Gets or sets the most bytes that one read returns.</summary>
    public int ChunkSize { get; set; } = int.MaxValue;

    /// <summary>Gets or sets what happens before each read, such as the wait for a slow program.</summary>
    public Func<Task> Reading { get; set; } = static () => Task.CompletedTask;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await Reading();

        // WHY: The content is no part of the base stream, because a read of a pipe can end after the stream was closed.
        var count = Math.Min(Math.Min(buffer.Length, ChunkSize), content.Length - _position);
        if (count > 0)
        {
            content.AsSpan(_position, count).CopyTo(buffer.Span);
            _position += count;
            Filled.Add(buffer[..count]);
        }

        return count;
    }
}
