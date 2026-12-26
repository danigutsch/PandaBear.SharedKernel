using System.Security.Cryptography;

namespace SharedKernel.Secrets;

/// <summary>Reads secret input into one array, up to a limit, and clears its own working copy.</summary>
internal static class PlaintextInput
{
    /// <summary>The most bytes <c>encrypt</c> reads.</summary>
    public const int MaxBytes = 16 * 1024 * 1024;

    /// <summary>Reads the stream to its end.</summary>
    /// <exception cref="InvalidOperationException">The stream is empty or longer than the limit.</exception>
    public static async Task<byte[]> Read(Stream input, CancellationToken cancellationToken) =>
        await Read(input, MaxBytes, "Standard input must hold between 1 byte and 16 MiB of plaintext.", cancellationToken).ConfigureAwait(false);

    /// <summary>Reads the stream to its end into one array, which the caller clears.</summary>
    /// <exception cref="InvalidOperationException">The stream is empty or longer than <paramref name="maxBytes"/>; the message is <paramref name="refusal"/>.</exception>
    public static async Task<byte[]> Read(Stream input, int maxBytes, string refusal, CancellationToken cancellationToken)
    {
        var buffer = new byte[maxBytes + 1];
        var length = 0;
        int read;
        try
        {
            while (length < buffer.Length && (read = await input.ReadAsync(buffer.AsMemory(length), cancellationToken).ConfigureAwait(false)) > 0)
            {
                length += read;
            }

            if (length == 0 || length > maxBytes)
            {
                throw new InvalidOperationException(refusal);
            }

            return buffer[..length];
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }
}
