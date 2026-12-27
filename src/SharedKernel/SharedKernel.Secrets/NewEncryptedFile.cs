using SharedKernel.IO;

namespace SharedKernel.Secrets;

/// <summary>
/// Creates an encrypted file under a name that nothing has yet, on Unix with mode 0600. The content is on the disk before the name appears, so a crash leaves
/// the whole file or none. On Linux the directories below the root are held open, so none of them is reached through a symbolic link, and the names are flushed too.
/// Elsewhere they are checked by path, one after another, so an exchange during the call is not noticed.
/// </summary>
internal static class NewEncryptedFile
{
    private const string LinkOnTheWay = "A directory of the file is a symbolic link; nothing was written.";

    /// <summary>Creates the file and its missing directories, and returns whether the name was free.</summary>
    /// <exception cref="InvalidOperationException">A directory of the file is a symbolic link.</exception>
    /// <exception cref="IOException">The file cannot be created.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static bool TryCreate(string root, EncryptedFilePath file, ReadOnlySpan<byte> content, CancellationToken cancellationToken)
    {
        string[] segments = file.Value.Split('/');
        return OperatingSystem.IsLinux()
            ? TryCreateHeld(root, segments, content, cancellationToken)
            : TryCreateByPath(root, segments, content, cancellationToken);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private static bool TryCreateHeld(string root, string[] segments, ReadOnlySpan<byte> content, CancellationToken cancellationToken)
    {
        const UnixFileMode everyone = (UnixFileMode)0b111_111_111;
        var directory = LinuxHeldDirectory.Open(Path.TrimEndingDirectorySeparator(FilePaths.ResolveLinks(root)));
        try
        {
            foreach (var segment in segments[..^1])
            {
                var next = directory.OpenOrCreateChild(segment, everyone);
                directory.Flush();
                directory.Dispose();
                directory = next;
            }

            var isCreated = SecureFile.TryCreate(directory.PathOf(segments[^1]), content, cancellationToken);
            directory.Flush();
            return isCreated;
        }
        finally
        {
            directory.Dispose();
        }
    }

    private static bool TryCreateByPath(string root, string[] segments, ReadOnlySpan<byte> content, CancellationToken cancellationToken)
    {
        var directory = root;
        foreach (var segment in segments[..^1])
        {
            directory = Path.Join(directory, segment);
            Directory.CreateDirectory(directory);
            if (new DirectoryInfo(directory).LinkTarget is not null)
            {
                throw new InvalidOperationException(LinkOnTheWay);
            }
        }

        return SecureFile.TryCreate(Path.Join(directory, segments[^1]), content, cancellationToken);
    }
}
