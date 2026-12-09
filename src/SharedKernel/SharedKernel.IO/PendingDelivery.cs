using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.IO;

/// <summary>One versioned, checksummed pending delivery, including the cursor from which it was read.</summary>
/// <param name="Previous">The committed predecessor, or null before first delivery.</param>
/// <param name="Batch">The content and cursor to be delivered.</param>
internal sealed record PendingDelivery(string? Previous, DeliveryBatch Batch)
{
    /// <summary>Maximum UTF-8 cursor length in the bounded on-disk framing.</summary>
    internal const int MaximumCursorBytes = 4096;
    private const int DigestBytes = SHA256.HashSizeInBytes;
    private static readonly UTF8Encoding Text = new(false, true);
    private static ReadOnlySpan<byte> Version => "Delivery/1\n"u8;

    /// <summary>Gets the largest possible on-disk frame for the configured payload limit.</summary>
    internal static int MaximumSize(int maximumPayload) => checked(DigestBytes + Version.Length + 2 * (MaximumCursorBytes + 1) + maximumPayload);

    /// <summary>Validates an opaque cursor, including cursors from an existing text checkpoint.</summary>
    /// <exception cref="InvalidDataException">The cursor is blank, contains a control character or exceeds the UTF-8 limit.</exception>
    internal static string Cursor(string cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor) || cursor.Any(char.IsControl) || Text.GetByteCount(cursor) > MaximumCursorBytes)
        {
            throw new InvalidDataException("A delivery cursor must be a bounded, nonempty line.");
        }

        return cursor;
    }

    /// <summary>Serializes one immutable payload with its predecessor, successor and integrity digest.</summary>
    internal byte[] Encode()
    {
        var header = Text.GetBytes((Previous ?? string.Empty) + "\n" + Batch.Cursor + "\n");
        var encoded = new byte[checked(DigestBytes + Version.Length + header.Length + Batch.Payload.Length)];
        var body = encoded.AsSpan(DigestBytes);
        Version.CopyTo(body);
        header.CopyTo(body[Version.Length..]);
        Batch.Payload.Span.CopyTo(body[(Version.Length + header.Length)..]);
        SHA256.HashData(body, encoded.AsSpan(0, DigestBytes));
        return encoded;
    }

    /// <summary>Reads the exact checked content that may be retried after the source has changed.</summary>
    /// <exception cref="InvalidDataException">The format, integrity digest or batch contents are invalid.</exception>
    internal static PendingDelivery Decode(byte[] encoded, int maximumPayload)
    {
        if (encoded.Length <= DigestBytes || !encoded.AsSpan(DigestBytes).StartsWith(Version)
            || !CryptographicOperations.FixedTimeEquals(encoded.AsSpan(0, DigestBytes), SHA256.HashData(encoded.AsSpan(DigestBytes))))
        {
            throw new InvalidDataException("The pending delivery is incomplete or has changed.");
        }

        var offset = DigestBytes + Version.Length;
        var previous = Line(encoded, ref offset);
        var next = Cursor(Line(encoded, ref offset));
        var payload = encoded.AsMemory(offset);
        if (payload.IsEmpty || payload.Length > maximumPayload || next == previous)
        {
            throw new InvalidDataException("The pending delivery has an invalid size or cursor.");
        }

        return new(previous.Length == 0 ? null : Cursor(previous), new(next, payload));
    }

    /// <summary>Reads stored cursor text without substituting invalid bytes.</summary>
    /// <exception cref="InvalidDataException">The stored cursor contains invalid UTF-8 bytes.</exception>
    internal static string ReadText(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return Text.GetString(bytes);
        }
        catch (DecoderFallbackException error)
        {
            throw new InvalidDataException("A stored delivery cursor is not valid UTF-8.", error);
        }
    }

    private static string Line(byte[] encoded, ref int offset)
    {
        var length = encoded.AsSpan(offset).IndexOf((byte)'\n');
        if (length is < 0 or > MaximumCursorBytes)
        {
            throw new InvalidDataException("The pending delivery has an invalid cursor length.");
        }

        var line = ReadText(encoded.AsSpan(offset, length));
        offset += length + 1;
        return line;
    }
}
