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
    /// <param name="content">The content that was checked.</param>
    /// <param name="name">The name of the copy.</param>
    /// <param name="mode">The mode of the copy.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public static PrivateCopy Create(ReadOnlySpan<byte> content, string name, UnixFileMode mode, CancellationToken cancellationToken)
    {
        PrivateCopy copy = new(Directory.CreateTempSubdirectory("backups-"), name);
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
