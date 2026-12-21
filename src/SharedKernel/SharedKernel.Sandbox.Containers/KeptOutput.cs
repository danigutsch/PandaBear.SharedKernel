using System.Text;

namespace SharedKernel.Sandbox.Containers;

/// <summary>A stream that takes any amount of output and keeps only the end of it.</summary>
internal sealed class KeptOutput(int limit) : Stream
{
    private readonly byte[] _kept = new byte[limit];
    private int _count;
    private bool _isShortened;

    /// <inheritdoc />
    public override bool CanRead => false;

    /// <inheritdoc />
    public override bool CanSeek => false;

    /// <inheritdoc />
    public override bool CanWrite => true;

    /// <inheritdoc />
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <summary>Returns the kept end as text. A character that was cut in half is left out.</summary>
    internal SandboxText ToText()
    {
        var start = 0;
        while (_isShortened && start < _count && (_kept[start] & 0xC0) == 0x80)
        {
            start++;
        }

        return new SandboxText(Encoding.UTF8.GetString(_kept, start, _count - start), _isShortened);
    }

    /// <inheritdoc />
    public override void Flush()
    {
    }

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLength(long value) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    /// <inheritdoc />
    public override void Write(ReadOnlySpan<byte> buffer)
    {
        var added = buffer.Length > _kept.Length ? buffer[^_kept.Length..] : buffer;
        var old = Math.Min(_count, _kept.Length - added.Length);
        _isShortened |= added.Length < buffer.Length || old < _count;
        _kept.AsSpan(_count - old, old).CopyTo(_kept);
        added.CopyTo(_kept.AsSpan(old));
        _count = old + added.Length;
    }

    /// <inheritdoc />
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Write(buffer.Span);
        return ValueTask.CompletedTask;
    }
}
