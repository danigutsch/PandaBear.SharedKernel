using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads a file that is about to be installed and checks that it is the approved one.</summary>
internal static class ApprovedSource
{
    private const int MaxBytes = 128 * 1024 * 1024;

    /// <summary>Returns the digest of the worker that comes with the tool.</summary>
    /// <param name="path">The worker, or <see langword="null"/> when the tool has none.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">There is no worker, or it is too large.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task<string> Digest(string? path, CancellationToken cancellationToken) =>
        path is not null && await BoundedReader.ReadFile(path, MaxBytes, cancellationToken).ConfigureAwait(false) is { } content
            ? Convert.ToHexString(SHA256.HashData(content))
            : throw new InvalidOperationException("This build of the tool comes without the backup worker. Declare workerSha256 and pass --worker.");

    /// <summary>Returns the checked content.</summary>
    /// <param name="path">The file, or <see langword="null"/> when the command line names none.</param>
    /// <param name="option">The option that names the file.</param>
    /// <param name="sha256">The approved digest.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The file is not given, too large, or not the approved one.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task<byte[]> Read(string? path, string option, string sha256, CancellationToken cancellationToken)
    {
        if (path is null)
        {
            throw new InvalidOperationException($"The approved file is not installed. Pass {option} with its path.");
        }

        var content = await BoundedReader.ReadFile(path, MaxBytes, cancellationToken).ConfigureAwait(false);
        return content is not null && Convert.ToHexString(SHA256.HashData(content)).Equals(sha256, StringComparison.OrdinalIgnoreCase)
            ? content
            : throw new InvalidOperationException($"{path} does not have the declared SHA-256.");
    }
}
