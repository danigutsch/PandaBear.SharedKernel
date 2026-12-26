using System.Runtime.Versioning;
using SharedKernel.IO;

namespace SharedKernel.Backups.Restic;

/// <summary>A copy of a checked file in a new owner-only directory, so that a later change of the file has no effect.</summary>
[SupportedOSPlatform("linux")]
internal sealed class PrivateCopy : IDisposable
{
    private readonly DirectoryInfo _directory;

    private PrivateCopy(DirectoryInfo directory, string name)
    {
        _directory = directory;
        Path = System.IO.Path.Join(directory.FullName, name);
    }

    /// <summary>Gets the path of the copy.</summary>
    public string Path { get; }

    /// <summary>Writes the copy.</summary>
    /// <param name="parent">The directory for temporary files.</param>
    /// <param name="content">The content that was checked.</param>
    /// <param name="name">The name of the copy.</param>
    /// <param name="mode">The mode of the copy.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <exception cref="InvalidOperationException">Another account can replace files in the directory for temporary files.</exception>
    public static PrivateCopy Create(string parent, ReadOnlySpan<byte> content, string name, UnixFileMode mode, CancellationToken cancellationToken)
    {
        RestoreDestination.RequireSafeParent(parent, home: null);
        PrivateCopy copy = new(Directory.CreateDirectory(
            System.IO.Path.Join(parent, $"backups-{Guid.NewGuid():N}"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute), name);
        try
        {
            SecureFile.WriteAllBytes(copy.Path, content, overwrite: false, cancellationToken);
            File.SetUnixFileMode(copy.Path, mode);
            return copy;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Delete(recursive: true);
}
