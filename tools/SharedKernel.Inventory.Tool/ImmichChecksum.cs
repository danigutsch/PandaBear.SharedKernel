using System.Security.Cryptography;

namespace SharedKernel.Inventory.Tool;

/// <summary>Computes the checksum under which Immich recognizes a file: SHA-1 of its bytes, which is the server's protocol, not a security decision of this tool.</summary>
internal static class ImmichChecksum
{
    private const int BufferSize = 1 << 20;

    /// <summary>Hashes a file with a read-only, shared open, streamed in chunks so that its size never decides memory use.</summary>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file may not be read.</exception>
    internal static async Task<string> OfFile(string path, CancellationToken ct)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (stream.ConfigureAwait(false))
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            var buffer = new byte[BufferSize];
            int read;
            while ((read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                hash.AppendData(buffer, 0, read);
            }

            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }
    }
}
