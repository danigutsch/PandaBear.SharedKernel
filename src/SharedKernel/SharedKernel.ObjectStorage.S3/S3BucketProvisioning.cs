using Amazon.S3;
using Amazon.S3.Model;

namespace SharedKernel.ObjectStorage.S3;

/// <summary>Creates the bucket of a store on first use, shared by every caller that needs it.</summary>
/// <param name="client">The S3 client.</param>
/// <param name="options">The store options.</param>
internal sealed class S3BucketProvisioning(IAmazonS3 client, S3ObjectStoreOptions options)
{
    private readonly Lock gate = new();
    private Task? creation;

    /// <summary>Creates the bucket once when the options ask for it; a failed creation is tried again by the next caller.</summary>
    /// <param name="ct">Cancels the wait of this caller, not the creation that other callers wait for.</param>
    internal async Task Ensure(CancellationToken ct)
    {
        if (!options.AutoProvisionBucket)
        {
            return;
        }

        Task current;
        lock (gate)
        {
            current = creation ??= Create();
        }

        try
        {
            await current.WaitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            if (current.IsFaulted || current.IsCanceled)
            {
                lock (gate)
                {
                    if (ReferenceEquals(creation, current))
                    {
                        creation = null;
                    }
                }
            }

            throw;
        }
    }

    private async Task Create()
    {
        using var timeout = new CancellationTokenSource(options.BucketProvisioningTimeout);
        try
        {
            await client.PutBucketAsync(new PutBucketRequest { BucketName = options.Bucket }, timeout.Token).ConfigureAwait(false);
        }
        catch (AmazonS3Exception exception) when (string.Equals(exception.ErrorCode, "BucketAlreadyOwnedByYou", StringComparison.Ordinal))
        {
            // A concurrent process created the application-owned bucket first.
        }
    }
}
