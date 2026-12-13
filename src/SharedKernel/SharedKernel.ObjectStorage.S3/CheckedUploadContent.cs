using SharedKernel.IO;

namespace SharedKernel.ObjectStorage.S3;

/// <summary>The content of a write after it passed every check, as a stream the client can rewind for each attempt.</summary>
internal sealed class CheckedUploadContent : IAsyncDisposable
{
    private const int MemoryThreshold = 1024 * 1024;
    private readonly SeekableContent? spooled;

    private CheckedUploadContent(Stream stream, SeekableContent? spooled)
    {
        Stream = stream;
        this.spooled = spooled;
    }

    /// <summary>Gets the checked content: the stream of the request, or the private copy when that cannot seek.</summary>
    internal Stream Stream { get; }

    /// <summary>Checks the length and the checksum of a write, copying content that cannot seek.</summary>
    /// <param name="request">The write request; its content stays open.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The checked content, which the caller disposes after the upload.</returns>
    /// <exception cref="ArgumentException">The checksum or the length of the request is invalid.</exception>
    /// <exception cref="InvalidDataException">The length or the checksum differs from the content.</exception>
    internal static async ValueTask<CheckedUploadContent> Open(ObjectWriteRequest request, CancellationToken ct)
    {
        VerifiedObjectContent.Validate(request);
        if (request.Content.CanSeek)
        {
            await VerifiedObjectContent.CopyTo(request, Stream.Null, ct).ConfigureAwait(false);
            return new CheckedUploadContent(request.Content, spooled: null);
        }

        var copy = await SeekableContent.Create(request.Content, request.Length, MemoryThreshold, ct).ConfigureAwait(false);
        try
        {
            await VerifiedObjectContent.CopyTo(request with { Content = copy.Content }, Stream.Null, ct).ConfigureAwait(false);
            return new CheckedUploadContent(copy.Content, copy);
        }
        catch
        {
            await copy.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (spooled is not null)
        {
            await spooled.DisposeAsync().ConfigureAwait(false);
        }
    }
}
