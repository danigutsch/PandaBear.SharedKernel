using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>Reads a file that the configuration names below the repository root.</summary>
[SupportedOSPlatform("linux")]
internal static class RepositoryFile
{
    /// <summary>
    /// Returns the content, or <see langword="null"/> when the file is missing, is not a regular file, is reached through a link, is too large,
    /// or cannot be read.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="path">The path relative to the root.</param>
    /// <param name="maxBytes">The largest size.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    public static async Task<byte[]?> Read(string root, string path, int maxBytes, CancellationToken cancellationToken)
    {
        try
        {
            using var stream = new FileStream(LinuxRegularFile.OpenRead(RepositoryPath.Parse(path).ResolveUnder(root)), FileAccess.Read);
            return await BoundedReader.ReadToEnd(stream, maxBytes, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
