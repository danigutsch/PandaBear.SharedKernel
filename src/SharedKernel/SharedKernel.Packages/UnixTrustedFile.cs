using System.Runtime.Versioning;
using SharedKernel.IO;
using SharedKernel.Workstation;

namespace SharedKernel.Packages;

/// <summary>
/// Reads a file under the rule of <see cref="TrustedSource"/> on a Unix without held directories. It checks the directories by path, so it cannot
/// exclude that one of them is exchanged between its check and the opening of the file. The file itself is checked again after it was opened.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal static class UnixTrustedFile
{
    /// <summary>Reads the file after a check of its status and of every directory from the root of the file system down to it.</summary>
    /// <param name="root">The absolute root of the repository, without links in its path.</param>
    /// <param name="file">The file below the root.</param>
    /// <param name="use">What happens with the file, for the message.</param>
    /// <param name="limit">The largest size in bytes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The content, or <see langword="null"/> when the file is larger.</returns>
    /// <exception cref="InvalidOperationException">Another account can change the file or a directory, or a link is in the path.</exception>
    /// <exception cref="IOException">The file or a directory does not exist or cannot be read.</exception>
    public static async Task<byte[]?> Read(string root, RepositoryPath file, string use, int limit, CancellationToken cancellationToken)
    {
        const string rootName = "the root of the repository";
        var status = UnixFileStatus.ReadPath(root);
        RequireType(status, UnixFileType.Directory, rootName, "directory");
        TrustedStatus.Require(status, rootName, use);
        TrustedStatus.RequireAncestors(root, status.IsOwnedByCurrentUser, use);
        var names = file.Value.Split('/');
        for (var count = 1; count < names.Length; count++)
        {
            var name = string.Join('/', names[..count]);
            var directory = UnixFileStatus.ReadPath(Path.Join(root, name));
            RequireType(directory, UnixFileType.Directory, name, "directory");
            TrustedStatus.Require(directory, name, use);
        }

        var path = Path.Join(root, file.Value);
        var expected = UnixFileStatus.ReadPath(path);

        // WHY: Opening a pipe would wait for its other end.
        RequireType(expected, UnixFileType.RegularFile, file.Value, "regular file");
        var stream = Open(path, expected, file.Value, use);
        await using (stream.ConfigureAwait(false))
        {
            return await BoundedReader.ReadToEnd(stream, limit, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Opens a file, and requires that it is the checked one and that no other account can change it.</summary>
    /// <param name="path">The absolute path.</param>
    /// <param name="expected">The status that was checked.</param>
    /// <param name="name">The path in the repository, for the message.</param>
    /// <param name="use">What happens with the file, for the message.</param>
    /// <exception cref="InvalidOperationException">The file is another one, or another account can change it.</exception>
    /// <exception cref="IOException">The file cannot be opened.</exception>
    internal static FileStream Open(string path, UnixFileStatus expected, string name, string use)
    {
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            var status = UnixFileStatus.Read(stream.SafeFileHandle);
            if (status.Device != expected.Device || status.Inode != expected.Inode)
            {
                throw new InvalidOperationException($"{name} changed while it was read.");
            }

            TrustedStatus.Require(status, name, use);
            return stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    private static void RequireType(UnixFileStatus status, UnixFileType type, string name, string kind)
    {
        if (status.Type != type)
        {
            throw new InvalidOperationException($"{name} must be a {kind}, not a link.");
        }
    }
}
