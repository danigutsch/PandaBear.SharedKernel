using SharedKernel.IO;

namespace SharedKernel.Secrets;

/// <summary>Retains the directory used to read a document for the life of its edit.</summary>
internal sealed class ReviewedFile(string root, RepositoryPath path) : IDisposable
{
    private readonly MoveDirectory directory = MoveDirectory.Open(root, path.ToString());
    private readonly string name = Path.GetFileName(path.ToString());

    /// <summary>Reads a regular file through the retained parent.</summary>
    /// <exception cref="InvalidOperationException">The document exceeds its bound or the path spelling differs.</exception>
    internal async Task<byte[]> Read(int limit, CancellationToken cancellationToken)
    {
        directory.RequireSpelling(name);
        using var file = directory.OpenFile(name);
        return await BoundedReader.ReadToEnd(file, limit, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The selected file exceeds its size limit.");
    }

    /// <summary>Revalidates the repository location, then publishes relative to the parent the editor reviewed.</summary>
    /// <exception cref="InvalidOperationException">The reviewed directory changed before publication.</exception>
    internal async Task Replace(byte[] original, string updated, CancellationToken cancellationToken)
    {
        using var current = MoveDirectory.Open(root, path.ToString());
        if (!directory.IsSameDirectory(current))
        {
            throw new InvalidOperationException("The reviewed directory changed. Open the document again.");
        }

        current.RequireSpelling(name);
        await directory.ReplaceReviewed(name, original, updated, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();
}
