using System.Globalization;
using Amazon.S3.Model;
using Amazon.S3;
using Microsoft.Extensions.Options;

namespace SharedKernel.ObjectStorage.S3;

/// <summary>
/// Stores objects in an S3-compatible bucket.
/// </summary>
public sealed class S3ObjectStore(
    IAmazonS3 client,
    IOptions<S3ObjectStoreOptions> storageOptions,
    TimeProvider timeProvider) : IObjectStore
{
    private const string Separator = "/";
    private readonly S3ObjectStoreOptions options = storageOptions.Value;
    private readonly S3BucketProvisioning bucket = new(client, storageOptions.Value);

    /// <inheritdoc />
    /// <remarks>
    /// The content is checked before the upload starts, so it is read twice. Content that cannot seek is first copied to memory, or to a
    /// private temporary file when it is larger than 1 MiB, which also lets the client repeat a failed upload.
    /// </remarks>
    public async ValueTask<ObjectWriteResult> Put(ObjectWriteRequest request, CancellationToken ct) => await S3ObjectStoreTelemetry.Trace("put", async () =>
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateKey(request.ObjectKey);
        var content = await CheckedUploadContent.Open(request, ct).ConfigureAwait(false);
        await using var _ = content.ConfigureAwait(false);
        await bucket.Ensure(ct).ConfigureAwait(false);

        // WHY: The client rewinds the stream before each attempt, and closes it by default.
        var putRequest = new PutObjectRequest
        {
            BucketName = options.Bucket,
            Key = request.ObjectKey,
            InputStream = content.Stream,
            AutoCloseStream = false,
            ContentType = request.ContentType,
            Headers = { ContentLength = request.Length }
        };
        if (request.Metadata is not null)
        {
            foreach (var (key, value) in request.Metadata)
            {
                putRequest.Metadata[key] = value;
            }
        }

        if (request.Checksum is not null)
        {
            putRequest.Metadata["checksum"] = request.Checksum;
        }

        await client.PutObjectAsync(putRequest, ct).ConfigureAwait(false);

        return new ObjectWriteResult(request.ObjectKey, GetPrivateUri(request.ObjectKey), GetPublicUri(request.ObjectKey), request.ContentType, request.Length, request.Checksum);
    }, ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async ValueTask<ObjectReadResult> OpenRead(string objectKey, CancellationToken ct) => await S3ObjectStoreTelemetry.Trace("open_read", async () =>
    {
        ValidateKey(objectKey);
        await bucket.Ensure(ct).ConfigureAwait(false);

        try
        {
            var response = await client.GetObjectAsync(new GetObjectRequest { BucketName = options.Bucket, Key = objectKey }, ct).ConfigureAwait(false);
            var checksum = GetMetadataValue(response.Metadata, "checksum");
            return new ObjectReadResult(objectKey, new S3ObjectResponseStream(response), response.Headers.ContentType, response.Headers.ContentLength, checksum);
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            throw new FileNotFoundException("The object is unavailable.", objectKey, exception);
        }
    }, ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async ValueTask<bool> Exists(string objectKey, CancellationToken ct) => await S3ObjectStoreTelemetry.Trace("exists", async () =>
    {
        ValidateKey(objectKey);
        await bucket.Ensure(ct).ConfigureAwait(false);

        try
        {
            _ = await client.GetObjectMetadataAsync(new GetObjectMetadataRequest { BucketName = options.Bucket, Key = objectKey }, ct).ConfigureAwait(false);
            return true;
        }
        catch (AmazonS3Exception exception) when (exception.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return false;
        }
    }, ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<string>> ListKeys(string prefix, CancellationToken ct) => await S3ObjectStoreTelemetry.Trace("list", async () =>
    {
        var objects = await List(prefix, ct).ConfigureAwait(false);
        return objects.Select(static item => item.Key).ToArray();
    }, ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async ValueTask<IReadOnlyList<ObjectInventoryItem>> ListObjects(string prefix, CancellationToken ct) => await S3ObjectStoreTelemetry.Trace("list", async () =>
    {
        var objects = await List(prefix, ct).ConfigureAwait(false);
        return objects.Select(static item => new ObjectInventoryItem(item.Key, ToUtcDateTimeOffset(item.LastModified.GetValueOrDefault()))).ToArray();
    }, ct).ConfigureAwait(false);

    /// <inheritdoc />
    public async ValueTask<ObjectUploadTicket> CreateUploadUrl(ObjectUploadRequest request, CancellationToken ct) => await S3ObjectStoreTelemetry.Trace("create_upload_url", async () =>
    {
        ArgumentNullException.ThrowIfNull(request);
        ct.ThrowIfCancellationRequested();
        ValidateKey(request.ObjectKey);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ContentType);
        if (request.ContentType.Contains('\r', StringComparison.Ordinal) || request.ContentType.Contains('\n', StringComparison.Ordinal))
        {
            throw new ArgumentException("Content type must not contain newlines.", nameof(request));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(request.Length);
        if (request.ExpiresAfter <= TimeSpan.Zero || request.ExpiresAfter > TimeSpan.FromDays(7))
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Upload lifetime must be positive and at most seven days.");
        }

        var expiresAt = timeProvider.GetUtcNow().Add(request.ExpiresAfter);
        var signingRequest = new GetPreSignedUrlRequest
        {
            BucketName = options.Bucket,
            Key = request.ObjectKey,
            Verb = HttpVerb.PUT,
            Protocol = options.Endpoint?.Scheme == Uri.UriSchemeHttp ? Protocol.HTTP : Protocol.HTTPS,
            ContentType = request.ContentType,
            Expires = expiresAt.UtcDateTime
        };
        signingRequest.Headers.ContentLength = request.Length;
        var uri = new Uri(await client.GetPreSignedURLAsync(signingRequest).ConfigureAwait(false));
        IReadOnlyDictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Content-Type"] = request.ContentType,
            ["Content-Length"] = request.Length.ToString(CultureInfo.InvariantCulture)
        };
        return new ObjectUploadTicket(request.ObjectKey, uri, expiresAt, headers);
    }, ct).ConfigureAwait(false);

    /// <inheritdoc />
    public Uri GetPublicUri(string objectKey)
    {
        ArgumentNullException.ThrowIfNull(objectKey);
        ValidateKey(objectKey);
        var baseUriKind = options.PublicBaseUri.IsAbsoluteUri ? UriKind.Absolute : UriKind.Relative;
        var baseUri = options.PublicBaseUri.OriginalString.EndsWith(Separator, StringComparison.Ordinal)
            ? options.PublicBaseUri
            : new Uri(options.PublicBaseUri.OriginalString + Separator, baseUriKind);
        var escapedKey = ObjectStorageKey.From(objectKey, options.MaxObjectKeyLength).ToEscapedPath();
        return baseUri.IsAbsoluteUri ? new Uri(baseUri, escapedKey) : new Uri(baseUri.OriginalString + escapedKey, UriKind.Relative);
    }

    /// <inheritdoc />
    public async ValueTask Delete(string objectKey, CancellationToken ct) => _ = await S3ObjectStoreTelemetry.Trace("delete", async () =>
    {
        ValidateKey(objectKey);
        await bucket.Ensure(ct).ConfigureAwait(false);
        await client.DeleteObjectAsync(new DeleteObjectRequest { BucketName = options.Bucket, Key = objectKey }, ct).ConfigureAwait(false);
        return true;
    }, ct).ConfigureAwait(false);

    private async Task<IReadOnlyList<S3Object>> List(string prefix, CancellationToken ct)
    {
        ValidatePrefix(prefix);
        await bucket.Ensure(ct).ConfigureAwait(false);
        var objects = new List<S3Object>();
        string? continuationToken = null;
        do
        {
            var response = await client.ListObjectsV2Async(new ListObjectsV2Request
            {
                BucketName = options.Bucket,
                Prefix = prefix,
                ContinuationToken = continuationToken
            }, ct).ConfigureAwait(false);
            objects.AddRange(response.S3Objects ?? []);
            continuationToken = response.IsTruncated.GetValueOrDefault() ? response.NextContinuationToken : null;
        }
        while (continuationToken is not null);

        return objects;
    }

    private Uri GetPrivateUri(string objectKey)
    {
        var endpoint = options.Endpoint ?? throw new InvalidOperationException("S3 endpoint must be configured.");
        var baseUri = endpoint.OriginalString.EndsWith(Separator, StringComparison.Ordinal)
            ? endpoint
            : new Uri(endpoint.OriginalString + Separator, UriKind.Absolute);
        var escapedKey = ObjectStorageKey.From(objectKey, options.MaxObjectKeyLength).ToEscapedPath();
        return new Uri(baseUri, $"{options.Bucket}/{escapedKey}");
    }

    private static string? GetMetadataValue(MetadataCollection metadata, string key)
    {
        if (metadata.Keys.Contains(key, StringComparer.Ordinal))
        {
            return metadata[key];
        }

        var headerKey = $"x-amz-meta-{key}";
        return metadata.Keys.Contains(headerKey, StringComparer.Ordinal) ? metadata[headerKey] : null;
    }

    private static DateTimeOffset ToUtcDateTimeOffset(DateTime value)
    {
        var utc = value.Kind == DateTimeKind.Unspecified
            ? DateTime.SpecifyKind(value, DateTimeKind.Utc)
            : value.ToUniversalTime();
        return new DateTimeOffset(utc);
    }

    private void ValidateKey(string objectKey)
    {
        if (!ObjectStorageKey.TryFrom(objectKey, out _, options.MaxObjectKeyLength))
        {
            throw new ArgumentException("Object key must be a relative slash-delimited path without dot segments.", nameof(objectKey));
        }
    }

    private void ValidatePrefix(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (!ObjectStoragePrefix.TryFrom(prefix, out _, options.MaxObjectKeyLength))
        {
            throw new ArgumentException("Object prefix must be relative and must not include dot segments.", nameof(prefix));
        }
    }
}
