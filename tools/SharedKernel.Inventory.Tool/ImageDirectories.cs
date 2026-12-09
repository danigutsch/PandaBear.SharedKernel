namespace SharedKernel.Inventory.Tool;

/// <summary>Lists a directory for a tree walk: in ordinal order, never through a symbolic link, and with messages that do not name the full path.</summary>
internal static class ImageDirectories
{
    /// <summary>Returns the entries of the directory.</summary>
    /// <param name="directory">The full path of the directory.</param>
    /// <param name="relative">The repository-relative path that a failure names.</param>
    /// <exception cref="IOException">The directory does not exist or cannot be read, or an entry is a symbolic link.</exception>
    internal static List<FileSystemInfo> Entries(string directory, string relative)
    {
        List<FileSystemInfo> entries;
        try
        {
            entries = [.. new DirectoryInfo(directory).EnumerateFileSystemInfos().OrderBy(static entry => entry.Name, StringComparer.Ordinal)];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException(ex is DirectoryNotFoundException ? $"{relative} does not exist." : $"{relative} cannot be read.", ex);
        }

        return entries.Find(static entry => entry.LinkTarget is not null) is { } link ? throw new IOException($"{relative}/{link.Name} is a symbolic link.") : entries;
    }
}
