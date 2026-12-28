namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>An input that keeps the buffers it filled, so a test can check that they were cleared.</summary>
internal sealed class RecordedInput(byte[] content) : MemoryStream(content)
{
    private readonly List<Memory<byte>> _buffers = [];

    /// <summary>Gets a value indicating whether the input was opened.</summary>
    public bool IsOpened { get; private set; }

    /// <summary>Gets a value indicating whether the input was read and every buffer that it filled holds only zeros now.</summary>
    public bool IsCleared => _buffers.Count > 0 && _buffers.TrueForAll(static buffer => !buffer.Span.ContainsAnyExcept((byte)0));

    /// <summary>Gets or sets what happens when the input is read.</summary>
    public Action Reading { get; set; } = static () => { };

    /// <summary>Opens the input.</summary>
    public Stream Open()
    {
        IsOpened = true;
        return this;
    }

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Reading();
        _buffers.Add(buffer);
        return await base.ReadAsync(buffer, cancellationToken);
    }
}
