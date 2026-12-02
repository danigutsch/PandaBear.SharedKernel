using SharedKernel.IO;

namespace SharedKernel.Secrets;

/// <summary>Reads or replaces an existing browser document using its exact repository spelling.</summary>
internal static class ReviewedFile
{
    /// <summary>Reads a regular file through checked, nonlinked parent directories.</summary>
    /// <exception cref="InvalidOperationException">The document exceeds its bound or the path spelling differs.</exception>
    internal static async Task<byte[]> Read(string root, RepositoryPath path, int limit, CancellationToken cancellationToken)
    {
        string relative = path.ToString();
        using var directory = MoveDirectory.Open(root, relative);
        string name = Path.GetFileName(relative);
        directory.RequireSpelling(name);
        using var file = directory.OpenFile(name);
        return await BoundedReader.ReadToEnd(file, limit, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The selected file exceeds its size limit.");
    }

    /// <summary>Revalidates the path spelling and replaces only the bytes the editor reviewed.</summary>
    internal static async Task Replace(string root, RepositoryPath path, byte[] original, string updated, TimeSpan timeout, CancellationToken cancellationToken)
    {
        string relative = path.ToString();
        using var directory = MoveDirectory.Open(root, relative);
        directory.RequireSpelling(Path.GetFileName(relative));
        await EncryptedFileReplacement.Replace(path.ResolveUnder(root), original, updated, timeout, cancellationToken).ConfigureAwait(false);
    }
}
