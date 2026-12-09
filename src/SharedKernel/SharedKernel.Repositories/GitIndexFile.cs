using System.Globalization;
using System.Text;

namespace SharedKernel.Repositories;

/// <summary>A regular staged file and the immutable object selected for it when the index was read.</summary>
public sealed record GitIndexFile
{
    private const int MaxIndexBytes = 64 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private GitIndexFile(string root, string path, string mode, string objectId) => (Root, Path, Mode, ObjectId) = (root, path, mode, objectId);

    /// <summary>Gets the repository-relative Git path.</summary>
    public string Path { get; }

    private string Root { get; }

    /// <summary>Gets the Git tree entry mode.</summary>
    internal string Mode { get; }

    /// <summary>Gets the immutable object ID selected by the index.</summary>
    internal string ObjectId { get; }

    /// <summary>Snapshots the staged regular files matching the supplied Git pathspecs in a single index read.</summary>
    /// <param name="root">The repository working directory.</param>
    /// <param name="pathspecs">Git pathspecs. An empty list selects the entire index from the repository root.</param>
    /// <param name="cancellationToken">Cancels the Git operation.</param>
    /// <returns>Files in Git index order. Each file retains its selected object ID across later changes to the index and working tree.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> or <paramref name="pathspecs"/> is null.</exception>
    /// <exception cref="InvalidDataException">The selected index contains a malformed or unmerged entry.</exception>
    /// <exception cref="InvalidOperationException">Git fails or the selection includes a symbolic link or submodule.</exception>
    public static async Task<IReadOnlyList<GitIndexFile>> List(string root, IReadOnlyList<string> pathspecs, CancellationToken cancellationToken) =>
        await List(root, pathspecs, indexFile: null, cancellationToken).ConfigureAwait(false);

    /// <summary>Snapshots regular files from an explicitly selected index, including a partial-commit hook's temporary index.</summary>
    /// <param name="root">The repository working directory.</param>
    /// <param name="pathspecs">The Git pathspecs to match.</param>
    /// <param name="indexFile">The selected index. Relative paths resolve from <paramref name="root"/>. A null value selects the repository index.</param>
    /// <param name="cancellationToken">Cancels the Git operation.</param>
    /// <returns>Files in Git index order bound to their selected objects.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> or a supplied <paramref name="indexFile"/> is empty or whitespace.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> or <paramref name="pathspecs"/> is null.</exception>
    /// <exception cref="InvalidDataException">The selection contains a malformed or unmerged entry.</exception>
    /// <exception cref="InvalidOperationException">Git fails or the selection includes a symbolic link or submodule.</exception>
    public static async Task<IReadOnlyList<GitIndexFile>> List(string root, IReadOnlyList<string> pathspecs, string? indexFile, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(pathspecs);
        root = System.IO.Path.GetFullPath(root);
        if (indexFile is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(indexFile);
            indexFile = System.IO.Path.GetFullPath(indexFile, root);
        }

        var files = await ReadIndex(root, pathspecs, cancellationToken, indexFile).ConfigureAwait(false);
        if (files.Any(static entry => entry.Mode is not ("100644" or "100755")))
        {
            throw new InvalidOperationException("The selected staged paths must all be regular files.");
        }

        return files;
    }

    /// <summary>Reads the exact staged object bytes, with checkout filters, replacement objects and network fetching disabled.</summary>
    /// <param name="maximumBytes">The positive maximum blob size.</param>
    /// <param name="cancellationToken">Cancels the Git operation.</param>
    /// <returns>The bytes of the selected object.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maximumBytes"/> is less than one.</exception>
    /// <exception cref="InvalidDataException">The object is unavailable or larger than the bound.</exception>
    public async Task<ReadOnlyMemory<byte>> Read(int maximumBytes, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumBytes);
        var metadata = await GitProcess.RunLocal(Root, ["cat-file", "--batch-check=%(objecttype) %(objectsize)"], 128, cancellationToken,
            Encoding.ASCII.GetBytes(ObjectId + "\n")).ConfigureAwait(false);
        if (metadata.ExitCode != 0 || metadata.StandardError.Length != 0 || Encoding.ASCII.GetString(metadata.StandardOutput.Span).TrimEnd('\n')
            .Split(' ') is not ["blob", var size] || !long.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out var length) || length > maximumBytes)
        {
            throw new InvalidDataException("The selected object must be an available blob within the size limit.");
        }

        var blob = await GitProcess.RunLocal(Root, ["cat-file", "blob", ObjectId], maximumBytes, cancellationToken).ConfigureAwait(false);
        return blob.ExitCode == 0 && blob.StandardError.Length == 0 && blob.StandardOutput.Length == length
            ? blob.StandardOutput : throw new InvalidDataException("Could not read the selected staged blob.");
    }

    /// <summary>Reads index records including links for callers that inspect their modes.</summary>
    /// <exception cref="InvalidDataException">Git cannot list the index or a staged record is invalid.</exception>
    internal static async Task<List<GitIndexFile>> ReadIndex(string root, IReadOnlyList<string> pathspecs, CancellationToken cancellationToken, string? indexFile = null)
    {
        var selection = pathspecs.Count == 0 ? [":(top)"] : pathspecs;
        var result = await GitProcess.RunLocal(root, ["ls-files", "--full-name", "--stage", "-z", "--", .. selection], MaxIndexBytes, cancellationToken, indexFile: indexFile).ConfigureAwait(false);
        if (result.ExitCode != 0 || result.StandardError.Length != 0)
        {
            throw new InvalidDataException("could not inspect staged paths");
        }

        List<GitIndexFile> entries = [];
        foreach (var record in StrictUtf8.GetString(result.StandardOutput.Span).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var tab = record.IndexOf('\t', StringComparison.Ordinal);
            if (tab < 0 || record[..tab].Split(' ') is not [var mode, var objectId, var stage] || mode is not ("100644" or "100755" or "120000" or "160000")
                || objectId.Length is not (40 or 64) || !objectId.All(char.IsAsciiHexDigit))
            {
                throw new InvalidDataException("could not inspect staged paths");
            }

            if (stage != "0")
            {
                throw new InvalidDataException("resolve unmerged paths before checking publication");
            }

            entries.Add(new GitIndexFile(root, record[(tab + 1)..], mode, objectId));
        }

        return entries;
    }
}
