namespace SharedKernel.Inventory.Tool;

/// <summary>Walks an import source read-only: nothing in the tree is opened for writing, moved, renamed or deleted, and a link is never followed out of it.</summary>
internal static class ImmichSourceTree
{
    private enum Kind
    {
        Link,
        Directory,
        IgnoredDirectory,
        NotMedia,
        Oversized,
        Media
    }

    /// <summary>Lists the files whose extension the server accepts, below every directory but the ignored ones, always recursively.</summary>
    /// <exception cref="IOException">A directory cannot be listed.</exception>
    /// <exception cref="UnauthorizedAccessException">A directory may not be listed.</exception>
    internal static ImmichSourceScan Scan(string root, ImmichPhotosDeclaration photos, ISet<string> extensions)
    {
        var origin = Path.GetFullPath(root);
        var files = new List<ImmichSourceFile>();
        var oversized = new List<string>();
        var (notMedia, links) = (0, 0);
        var pending = new Stack<DirectoryInfo>([new DirectoryInfo(origin)]);
        while (pending.Count > 0)
        {
            foreach (var entry in pending.Pop().EnumerateFileSystemInfos())
            {
                switch (Classify(entry, photos, extensions))
                {
                    case Kind.Link:
                        links++;
                        break;
                    case Kind.Directory:
                        pending.Push((DirectoryInfo)entry);
                        break;
                    case Kind.NotMedia:
                        notMedia++;
                        break;
                    case Kind.Oversized:
                        oversized.Add(Relative(origin, entry));
                        break;
                    case Kind.Media:
                        files.Add(new(Relative(origin, entry), entry.FullName, ((FileInfo)entry).Length, entry.LastWriteTimeUtc));
                        break;
                    default:
                        break;
                }
            }
        }

        return new([.. files.OrderBy(static file => file.Relative, StringComparer.Ordinal)], notMedia, links, [.. oversized.Order(StringComparer.Ordinal)]);
    }

    private static Kind Classify(FileSystemInfo entry, ImmichPhotosDeclaration photos, ISet<string> extensions)
    {
        if (entry.LinkTarget is not null || entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            return Kind.Link;
        }

        if (entry is DirectoryInfo directory)
        {
            return photos.IgnoreDirectories.Contains(directory.Name, StringComparer.Ordinal) ? Kind.IgnoredDirectory : Kind.Directory;
        }

        if (!extensions.Contains(entry.Extension))
        {
            return Kind.NotMedia;
        }

        return ((FileInfo)entry).Length > photos.MaxFileBytes ? Kind.Oversized : Kind.Media;
    }

    private static string Relative(string origin, FileSystemInfo entry) => Path.GetRelativePath(origin, entry.FullName).Replace('\\', '/');
}
