using System.Formats.Tar;

namespace SharedKernel.IO;

/// <summary>
/// Reads an uncompressed tar stream without trusting it: one named file up to a limit, or the whole tree into a directory
/// that no entry can leave. The caller decompresses, for example with a <c>GZipStream</c>, and has already verified the
/// archive bytes, for example with <see cref="PinnedDownload"/>.
/// </summary>
public static class TarContent
{
    private const UnixFileMode PlainFile = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode ExecutableFile = PlainFile | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    /// <summary>
    /// Copies the one regular file named <paramref name="member"/> to <paramref name="destination"/>. The other entries are
    /// read past without being stored, so only the member counts toward <paramref name="maxBytes"/>.
    /// </summary>
    /// <param name="archive">The uncompressed tar stream, read to its end. It stays open.</param>
    /// <param name="member">The exact entry name, with forward slashes.</param>
    /// <param name="destination">Receives the file content. It stays open.</param>
    /// <param name="maxBytes">The largest accepted file.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="ArgumentNullException">A stream is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="member"/> is null or empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="InvalidDataException">
    /// The archive is malformed, has no such entry, has it more than once, has it as a link or another non-file, or the file
    /// is larger than <paramref name="maxBytes"/>. Nothing is written for a file over the limit.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task CopyFile(Stream archive, string member, Stream destination, long maxBytes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentException.ThrowIfNullOrEmpty(member);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        var found = false;
        var reader = new TarReader(archive, leaveOpen: true);
        await using (reader.ConfigureAwait(false))
        {
            // The scan continues after the match, so a second entry of the same name cannot replace the verified one later.
            while (await Next(reader, ct).ConfigureAwait(false) is { } entry)
            {
                if (!string.Equals(entry.Name, member, StringComparison.Ordinal))
                {
                    continue;
                }

                if (found || !IsRegularFile(entry))
                {
                    throw new InvalidDataException($"Archive entry {member} is not a single regular file.");
                }

                if (entry.Length > maxBytes)
                {
                    throw new InvalidDataException($"Archive entry {member} is larger than {maxBytes} bytes.");
                }

                found = true;
                if (entry.DataStream is { } data)
                {
                    await data.CopyToAsync(destination, ct).ConfigureAwait(false);
                }
            }
        }

        if (!found)
        {
            throw new InvalidDataException($"The archive has no entry {member}.");
        }
    }

    /// <summary>Reads the sole regular file of an uncompressed tar archive.</summary>
    /// <param name="archive">The uncompressed archive, positioned at its start. It stays open.</param>
    /// <param name="member">The exact file name expected in the archive.</param>
    /// <param name="maxBytes">The largest accepted file, in bytes.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The file bytes after the entire entry list has been checked.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="archive"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="member"/> is null or empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="InvalidDataException">The archive does not contain exactly the named regular file within the limit.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task<byte[]> ReadSingleFile(Stream archive, string member, int maxBytes, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentException.ThrowIfNullOrEmpty(member);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);

        var reader = new TarReader(archive, leaveOpen: true);
        await using (reader.ConfigureAwait(false))
        {
            var entry = await Next(reader, ct).ConfigureAwait(false);
            if (entry is null || !string.Equals(entry.Name, member, StringComparison.Ordinal) || !IsRegularFile(entry))
            {
                throw new InvalidDataException($"Expected a single regular file named {member}.");
            }

            if (entry.Length > maxBytes)
            {
                throw new InvalidDataException($"Archive entry {member} is larger than {maxBytes} bytes.");
            }

            var bytes = entry.DataStream is { } data
                ? await BoundedReader.ReadToEnd(data, maxBytes, ct).ConfigureAwait(false)
                : Array.Empty<byte>();
            if (bytes is null || bytes.LongLength != entry.Length || await Next(reader, ct).ConfigureAwait(false) is not null)
            {
                throw new InvalidDataException($"Expected a single complete file named {member}.");
            }

            return bytes;
        }
    }

    /// <summary>
    /// Extracts the files and directories of <paramref name="archive"/> into <paramref name="directory"/>, which must be
    /// absent or empty. Every entry path is made of plain names, so no entry is written outside the directory. A file
    /// keeps only whether its owner may execute it; ownership, other mode bits and times are not restored. Extract into a
    /// staging directory and discard it when this fails: a failure leaves the entries written so far.
    /// </summary>
    /// <param name="archive">The uncompressed tar stream, read to its end. It stays open.</param>
    /// <param name="directory">The directory that receives the tree.</param>
    /// <param name="options">The limits and the layout.</param>
    /// <param name="ct">Cancels the extraction.</param>
    /// <exception cref="ArgumentNullException"><paramref name="archive"/> or <paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="directory"/> is null or empty.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit or the strip count of <paramref name="options"/> is negative.</exception>
    /// <exception cref="InvalidDataException">
    /// The archive is malformed, goes over a limit, repeats a path, or holds an entry with an unsafe path, a hard link, a
    /// device, a link that is not allowed, or a link whose target leaves the directory or passes through another link.
    /// </exception>
    /// <exception cref="IOException"><paramref name="directory"/> is not empty, or an entry cannot be written.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public static async Task Extract(Stream archive, string directory, TarExtraction options, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentException.ThrowIfNullOrEmpty(directory);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaxBytes, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.MaxEntries, nameof(options));
        ArgumentOutOfRangeException.ThrowIfNegative(options.StripComponents, nameof(options));
        var root = Path.GetFullPath(directory);
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
        {
            throw new IOException($"The extraction directory is not empty: {root}");
        }

        Directory.CreateDirectory(root);
        var links = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var entries = 0;
        var bytes = 0L;
        var reader = new TarReader(archive, leaveOpen: true);
        await using (reader.ConfigureAwait(false))
        {
            while (await Next(reader, ct).ConfigureAwait(false) is { } entry)
            {
                if (entry.EntryType is TarEntryType.GlobalExtendedAttributes)
                {
                    continue;
                }

                if (++entries > options.MaxEntries)
                {
                    throw new InvalidDataException($"The archive holds more than {options.MaxEntries} entries.");
                }

                var isDirectory = entry.EntryType is TarEntryType.Directory;
                var name = isDirectory && entry.Name.Length != 0 && entry.Name[^1] == '/' ? entry.Name[..^1] : entry.Name;
                var segments = name.Split('/');
                if (!segments.All(IsPlainName) || (options.Root is { } top && !string.Equals(segments[0], top, StringComparison.Ordinal)))
                {
                    throw new InvalidDataException($"Archive entry '{entry.Name}' has an unsafe path.");
                }

                if (segments.Length <= options.StripComponents)
                {
                    continue;
                }

                segments = segments[options.StripComponents..];
                if (Enumerable.Range(1, segments.Length - 1).Any(length => links.ContainsKey(string.Join('/', segments[..length]))))
                {
                    throw new InvalidDataException($"Archive entry '{entry.Name}' is below a link.");
                }

                var path = Path.Combine([root, .. segments]);
                if (isDirectory)
                {
                    Directory.CreateDirectory(path);
                }
                else if (IsRegularFile(entry))
                {
                    bytes += entry.Length;
                    if (bytes > options.MaxBytes)
                    {
                        throw new InvalidDataException($"The archive expands to more than {options.MaxBytes} bytes.");
                    }

                    await WriteFile(entry, path, ct).ConfigureAwait(false);
                }
                else if (entry.EntryType is TarEntryType.SymbolicLink && options.SymbolicLinks)
                {
                    links.Add(string.Join('/', segments), Crossed(entry, segments));
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    CreateLink(entry, path);
                }
                else
                {
                    throw new InvalidDataException($"Archive entry '{entry.Name}' is not a regular file or a directory.");
                }
            }
        }

        // A link is checked against every other link only now, because a later entry can turn a path it crosses into one.
        foreach (var (link, crossed) in links)
        {
            if (crossed.Any(links.ContainsKey))
            {
                throw new InvalidDataException($"Archive link '{link}' passes through another link.");
            }
        }
    }

    private static async ValueTask<TarEntry?> Next(TarReader reader, CancellationToken ct)
    {
        try
        {
            return await reader.GetNextEntryAsync(copyData: false, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is FormatException or EndOfStreamException or NotSupportedException)
        {
            throw new InvalidDataException("The archive is not a valid tar stream.", exception);
        }
    }

    private static async Task WriteFile(TarEntry entry, string path, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        FileStream file;
        try
        {
            file = new FileStream(path, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Options = FileOptions.Asynchronous });
        }
        catch (IOException) when (File.Exists(path) || Directory.Exists(path))
        {
            throw new InvalidDataException($"Archive entry '{entry.Name}' repeats a path.");
        }

        await using (file.ConfigureAwait(false))
        {
            if (entry.DataStream is { } data)
            {
                await data.CopyToAsync(file, ct).ConfigureAwait(false);
            }

            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(file.SafeFileHandle, (entry.Mode & UnixFileMode.UserExecute) != 0 ? ExecutableFile : PlainFile);
            }
        }
    }

    private static void CreateLink(TarEntry entry, string path)
    {
        try
        {
            File.CreateSymbolicLink(path, entry.LinkName);
        }
        catch (IOException) when (File.Exists(path) || Directory.Exists(path))
        {
            throw new InvalidDataException($"Archive entry '{entry.Name}' repeats a path.");
        }
    }

    // Walks the target from the directory of the link and returns every path it crosses before the last one, relative to
    // the extraction root. A crossed path that is itself a link would move the rest of the walk somewhere this check cannot see.
    private static List<string> Crossed(TarEntry entry, string[] link)
    {
        List<string> resolved = [.. link[..^1]];
        List<string> crossed = [];
        var target = entry.LinkName.Split('/');
        for (var index = 0; index < target.Length; index++)
        {
            var segment = target[index];
            if (segment == "..")
            {
                if (resolved.Count == 0)
                {
                    throw new InvalidDataException($"Archive link '{entry.Name}' leaves the extraction directory.");
                }

                resolved.RemoveAt(resolved.Count - 1);
            }
            else if (IsPlainName(segment))
            {
                resolved.Add(segment);
                if (index < target.Length - 1)
                {
                    crossed.Add(string.Join('/', resolved));
                }
            }
            else
            {
                // An absolute target starts with an empty segment; a self reference could name the root through a link.
                throw new InvalidDataException($"Archive link '{entry.Name}' has an unsafe target.");
            }
        }

        return crossed;
    }

    private static bool IsRegularFile(TarEntry entry) =>
        entry.EntryType is TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile;

    private static bool IsPlainName(string segment) =>
        segment.Length > 0
        && segment is not ("." or "..")
        && !segment.Any(static character => character is '\\' or ':' || char.IsControl(character));
}
