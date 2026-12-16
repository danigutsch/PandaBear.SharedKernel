// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using System.Diagnostics.CodeAnalysis;

namespace SharedKernel.HttpClients;

/// <summary>
/// Wraps the stream of a file that an upload sends, so that a failed read of that local file is not taken for a failed request.
/// </summary>
/// <remarks>
/// <see cref="HttpClient"/> reports an <see cref="IOException"/> from the request content as a transport failure, which a caller
/// would show as "the server could not be reached" although the file broke. This stream throws a <see cref="NotSupportedException"/>
/// instead, which the client lets through unchanged. Catch it with <see cref="TryGetReadFailure"/> and rethrow the original
/// <see cref="IOException"/>. Disposing it disposes the source.
/// </remarks>
public sealed class UploadSourceStream : Stream
{
    private static readonly object ReadFailureKey = new();

    private readonly Stream _source;

    /// <summary>Initializes the wrapper.</summary>
    /// <param name="source">The stream of the file. This stream owns it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    public UploadSourceStream(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
    }

    /// <inheritdoc />
    public override bool CanRead => _source.CanRead;

    /// <inheritdoc />
    public override bool CanSeek => _source.CanSeek;

    /// <inheritdoc />
    public override bool CanWrite => _source.CanWrite;

    /// <inheritdoc />
    public override long Length => _source.Length;

    /// <inheritdoc />
    public override long Position
    {
        get => _source.Position;
        set => _source.Position = value;
    }

    /// <summary>Finds the failed read of the source in an exception that came out of the request.</summary>
    /// <param name="exception">The exception that the send threw.</param>
    /// <param name="failure">The <see cref="IOException"/> of the source.</param>
    /// <returns><see langword="true"/> when the exception came from a read of the source.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="exception"/> is null.</exception>
    public static bool TryGetReadFailure(Exception exception, [NotNullWhen(true)] out IOException? failure)
    {
        ArgumentNullException.ThrowIfNull(exception);
        failure = exception.Data[ReadFailureKey] as IOException;
        return failure is not null;
    }

    /// <inheritdoc />
    public override void Flush() => _source.Flush();

    /// <inheritdoc />
    public override int Read(byte[] buffer, int offset, int count)
    {
        try
        {
            return _source.Read(buffer, offset, count);
        }
        catch (IOException exception)
        {
            throw Wrap(exception);
        }
    }

    /// <inheritdoc />
    public override int Read(Span<byte> buffer)
    {
        try
        {
            return _source.Read(buffer);
        }
        catch (IOException exception)
        {
            throw Wrap(exception);
        }
    }

    /// <inheritdoc />
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        try
        {
            return await _source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException exception)
        {
            cancellationToken.ThrowIfCancellationRequested();
            throw Wrap(exception);
        }
    }

    /// <inheritdoc />
    public override long Seek(long offset, SeekOrigin origin) => _source.Seek(offset, origin);

    /// <inheritdoc />
    public override void SetLength(long value) => _source.SetLength(value);

    /// <inheritdoc />
    public override void Write(byte[] buffer, int offset, int count) => _source.Write(buffer, offset, count);

    /// <inheritdoc />
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _source.Dispose();
        }

        base.Dispose(disposing);
    }

    private static NotSupportedException Wrap(IOException failure)
    {
        var exception = new NotSupportedException("The local upload stream could not be read.", failure);
        exception.Data[ReadFailureKey] = failure;
        return exception;
    }
}
