namespace SharedKernel.IO;

/// <summary>Retains the exact bytes of one unacknowledged delivery and advances its text cursor after acceptance.</summary>
public static class CheckpointedDelivery
{
    /// <summary>Previews or delivers one bounded batch from a source with an opaque cursor.</summary>
    /// <param name="directory">A private state directory reserved for this source and receiver. Apply requires it to exist.</param>
    /// <param name="maximumPayload">Positive byte limit for both newly read and retained batches.</param>
    /// <param name="apply">Whether to stage the bytes, call the receiver and commit the cursor.</param>
    /// <param name="read">Reads the next batch from the acknowledged cursor, or returns null when there is no data.</param>
    /// <param name="send">Completes successfully only after the receiver accepts the exact supplied bytes.</param>
    /// <param name="ct">Cancellation before acknowledgment preserves the pending batch.</param>
    /// <returns>The number of payload bytes available or delivered, or zero when caught up.</returns>
    /// <remarks>Each directory uses cursor, .lock and pending.batch. A preview creates no files and never calls the receiver.
    /// Apply holds an exclusive lease. A stopped sender retries an already staged batch even if its source has rotated.
    /// A receiver may see the same bytes more than once if it accepted a request before the cursor was committed.</remarks>
    /// <exception cref="ArgumentException">The directory is invalid or the configured limit cannot be represented.</exception>
    /// <exception cref="ArgumentNullException">A callback is null.</exception>
    /// <exception cref="IOException">Another writer owns the lease, or the state could not be read or published.</exception>
    /// <exception cref="InvalidDataException">A cursor, retained batch or source result is invalid.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static async Task<int> Run(string directory, int maximumPayload, bool apply,
        Func<string?, CancellationToken, Task<DeliveryBatch?>> read, Func<ReadOnlyMemory<byte>, CancellationToken, Task> send, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumPayload);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maximumPayload, Array.MaxLength - PendingDelivery.MaximumSize(0));
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(send);
        ct.ThrowIfCancellationRequested();

        var cursorPath = Path.Combine(directory, "cursor");
        var pendingPath = Path.Combine(directory, "pending.batch");
        using var lease = apply ? File.Open(Path.Combine(directory, ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None) : null;
        var stored = await ReadState(cursorPath, PendingDelivery.MaximumCursorBytes + 2, ct).ConfigureAwait(false);
        var cursor = stored is null ? null : PendingDelivery.Cursor(PendingDelivery.ReadText(stored).TrimEnd('\r', '\n'));
        var pending = await Retained(pendingPath, cursor, maximumPayload, apply, ct).ConfigureAwait(false)
            ?? await ReadNext(pendingPath, cursor, maximumPayload, apply, read, ct).ConfigureAwait(false);
        if (pending is null)
        {
            return 0;
        }

        if (apply)
        {
            await send(pending.Batch.Payload, ct).ConfigureAwait(false);
            SecureFile.WriteAllText(cursorPath, pending.Batch.Cursor + "\n", overwrite: true, ct);
            File.Delete(pendingPath);
        }

        return pending.Batch.Payload.Length;
    }

    private static async Task<PendingDelivery?> ReadNext(string path, string? cursor, int maximumPayload, bool apply,
        Func<string?, CancellationToken, Task<DeliveryBatch?>> read, CancellationToken ct)
    {
        var next = await read(cursor, ct).ConfigureAwait(false);
        if (next is null)
        {
            return null;
        }

        if (next.Payload.IsEmpty || next.Payload.Length > maximumPayload || PendingDelivery.Cursor(next.Cursor) == cursor)
        {
            throw new InvalidDataException("The delivery source returned no progress or exceeded its configured limit.");
        }

        var pending = new PendingDelivery(cursor, next);
        if (!apply)
        {
            return pending;
        }

        SecureFile.WriteAllBytes(path, pending.Encode(), overwrite: false, ct);
        return await Retained(path, cursor, maximumPayload, apply: false, ct).ConfigureAwait(false)
            ?? throw new InvalidDataException("The staged delivery could not be read back.");
    }

    private static async Task<PendingDelivery?> Retained(string path, string? cursor, int maximumPayload, bool apply, CancellationToken ct)
    {
        var stored = await ReadState(path, PendingDelivery.MaximumSize(maximumPayload), ct).ConfigureAwait(false);
        if (stored is null)
        {
            return null;
        }

        var pending = PendingDelivery.Decode(stored, maximumPayload);
        if (pending.Batch.Cursor == cursor)
        {
            if (apply)
            {
                File.Delete(path);
            }

            return null;
        }

        return pending.Previous == cursor ? pending : throw new InvalidDataException("The retained delivery does not follow the acknowledged cursor.");
    }

    private static async Task<byte[]?> ReadState(string path, int limit, CancellationToken ct)
    {
        try
        {
            return await BoundedReader.ReadFile(path, limit, ct).ConfigureAwait(false)
                ?? throw new InvalidDataException("The stored delivery state exceeds its configured limit.");
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }
}
