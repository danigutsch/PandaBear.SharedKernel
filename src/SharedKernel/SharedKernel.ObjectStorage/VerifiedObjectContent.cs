// Adapted from ViajantesTurismo. See NOTICE.ViajantesTurismo.txt for the MIT license and attribution.

using System.Buffers;
using System.Security.Cryptography;

namespace SharedKernel.ObjectStorage;

/// <summary>Checks the content of a write the way <see cref="IObjectStore.Put" /> promises, for stores that implement it.</summary>
public static class VerifiedObjectContent
{
    private const string Sha256Prefix = "sha256:";
    private const int BufferSize = 81_920;
    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdefABCDEF");

    /// <summary>Checks what a write declares about its content, without reading the content.</summary>
    /// <param name="request">The write request.</param>
    /// <exception cref="ArgumentNullException">The request or its content is null.</exception>
    /// <exception cref="ArgumentException">The checksum is not <c>sha256:</c> followed by 64 hexadecimal digits.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative.</exception>
    public static void Validate(ObjectWriteRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Content, nameof(request));
        _ = ParseChecksum(request);
        if (request.Length < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), request.Length, "Object length must not be negative.");
        }
    }

    /// <summary>
    /// Copies the content of a write, seekable content from its start, and checks that it has the declared length and matches the
    /// checksum, if the write has one. The content stays open and is never held in memory as a whole.
    /// </summary>
    /// <remarks>The destination has received bytes by the time a difference shows, so publish it only after this completes.</remarks>
    /// <param name="request">The write request.</param>
    /// <param name="destination">Receives the content; <see cref="Stream.Null" /> checks it only.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>A task that completes when the whole content is copied and checked.</returns>
    /// <exception cref="ArgumentNullException">The request, its content or the destination is null.</exception>
    /// <exception cref="ArgumentException">The checksum is not <c>sha256:</c> followed by 64 hexadecimal digits.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative.</exception>
    /// <exception cref="InvalidDataException">The length or the checksum differs from the content.</exception>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static async ValueTask CopyTo(ObjectWriteRequest request, Stream destination, CancellationToken ct)
    {
        Validate(request);
        ArgumentNullException.ThrowIfNull(destination);
        var expectedHash = ParseChecksum(request);
        var source = request.Content;
        if (source.CanSeek)
        {
            source.Position = 0;
        }

        using var hash = expectedHash is not null ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        try
        {
            var remaining = request.Length;
            while (remaining > 0)
            {
                var read = await source.ReadAsync(buffer.AsMemory(0, (int)Math.Min(BufferSize, remaining)), ct).ConfigureAwait(false);
                if (read == 0)
                {
                    throw new InvalidDataException("The content is shorter than the declared object length.");
                }

                hash?.AppendData(buffer, 0, read);
                await destination.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                remaining -= read;
            }

            if (await source.ReadAsync(buffer.AsMemory(0, 1), ct).ConfigureAwait(false) != 0)
            {
                throw new InvalidDataException("The content is longer than the declared object length.");
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        if (hash is not null && !CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), expectedHash))
        {
            throw new InvalidDataException("The content does not match the supplied checksum.");
        }
    }

    private static byte[]? ParseChecksum(ObjectWriteRequest request)
    {
        if (string.IsNullOrEmpty(request.Checksum))
        {
            return null;
        }

        var hex = request.Checksum.StartsWith(Sha256Prefix, StringComparison.OrdinalIgnoreCase)
            ? request.Checksum.AsSpan(Sha256Prefix.Length)
            : default;
        if (hex.Length != SHA256.HashSizeInBytes * 2 || hex.IndexOfAnyExcept(HexDigits) >= 0)
        {
            throw new ArgumentException("The checksum must be sha256: followed by 64 hexadecimal digits.", nameof(request));
        }

        return Convert.FromHexString(hex);
    }
}
