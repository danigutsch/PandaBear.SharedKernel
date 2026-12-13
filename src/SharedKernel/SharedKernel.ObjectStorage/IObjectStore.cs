namespace SharedKernel.ObjectStorage;

/// <summary>
/// Stores objects in a provider-neutral object store.
/// </summary>
public interface IObjectStore
{
    /// <summary>
    /// Writes an object to storage.
    /// </summary>
    /// <remarks>
    /// Every store reads seekable content from its start, whatever its position, and other content from where it is. It stores the object
    /// only when the content has the declared length and matches the checksum, if the request has one. The content stays open: the caller
    /// disposes it. A store can read the content more than once, so nothing else can use it until the write completes. Implementations
    /// check the content with <see cref="VerifiedObjectContent" />.
    /// </remarks>
    /// <param name="request">The write request.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The stored object result.</returns>
    /// <exception cref="ArgumentNullException">The request or its content is null.</exception>
    /// <exception cref="ArgumentException">The object key is invalid, or the checksum is not <c>sha256:</c> followed by 64 hexadecimal digits.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative.</exception>
    /// <exception cref="InvalidDataException">The length or the checksum differs from the content; nothing was stored.</exception>
    ValueTask<ObjectWriteResult> Put(ObjectWriteRequest request, CancellationToken ct);

    /// <summary>
    /// Opens a stored object for reading.
    /// </summary>
    /// <param name="objectKey">The application-owned object key.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The stored object content and metadata.</returns>
    ValueTask<ObjectReadResult> OpenRead(string objectKey, CancellationToken ct);

    /// <summary>
    /// Returns whether an object exists.
    /// </summary>
    /// <param name="objectKey">The application-owned object key.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns><see langword="true" /> when the object exists.</returns>
    ValueTask<bool> Exists(string objectKey, CancellationToken ct);

    /// <summary>
    /// Lists stored object keys below a prefix.
    /// </summary>
    /// <param name="prefix">The application-owned key prefix; the empty string lists every object.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching object keys.</returns>
    /// <exception cref="ArgumentNullException">The prefix is null.</exception>
    ValueTask<IReadOnlyList<string>> ListKeys(string prefix, CancellationToken ct);

    /// <summary>
    /// Lists stored objects below a prefix with cleanup-relevant metadata.
    /// </summary>
    /// <param name="prefix">The application-owned key prefix; the empty string lists every object.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The matching objects.</returns>
    /// <exception cref="ArgumentNullException">The prefix is null.</exception>
    ValueTask<IReadOnlyList<ObjectInventoryItem>> ListObjects(string prefix, CancellationToken ct);

    /// <summary>
    /// Derives the public URI for an object key without requiring it to be stored in metadata.
    /// </summary>
    /// <param name="objectKey">The application-owned object key.</param>
    /// <returns>The public URI.</returns>
    Uri GetPublicUri(string objectKey);

    /// <summary>
    /// Creates a time-limited upload ticket for direct uploads.
    /// </summary>
    /// <param name="request">The upload request.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The upload ticket.</returns>
    ValueTask<ObjectUploadTicket> CreateUploadUrl(ObjectUploadRequest request, CancellationToken ct);

    /// <summary>
    /// Deletes an object if it exists.
    /// </summary>
    /// <param name="objectKey">The application-owned object key.</param>
    /// <param name="ct">The cancellation token.</param>
    ValueTask Delete(string objectKey, CancellationToken ct);
}
