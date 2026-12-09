using System.Formats.Tar;

namespace SharedKernel.IO;

/// <summary>Writes entries into an empty extraction directory and checks link targets once all entries are known.</summary>
internal sealed class TarExtractionTree(string root, TarExtraction options)
{
    private const UnixFileMode PlainFile = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const UnixFileMode ExecutableFile = PlainFile | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;

    private readonly Dictionary<string, List<string>> _links = new(StringComparer.Ordinal);
    private int _entries;
    private long _bytes;

    /// <summary>Checks and writes an entry, recording its contribution to the tree limits.</summary>
    /// <exception cref="InvalidDataException">The entry is unsafe, unsupported, or exceeds an extraction limit.</exception>
    internal async Task Write(TarEntry entry, CancellationToken ct)
    {
        if (++_entries > options.MaxEntries)
        {
            throw new InvalidDataException($"The archive holds more than {options.MaxEntries} entries.");
        }

        var isDirectory = entry.EntryType is TarEntryType.Directory;
        var segments = EntryPath(entry, isDirectory);
        if (segments.Length == 0)
        {
            return;
        }

        var path = Path.Combine([root, .. segments]);
        if (isDirectory)
        {
            Directory.CreateDirectory(path);
        }
        else if (TarContent.IsRegularFile(entry))
        {
            _bytes += entry.Length;
            if (_bytes > options.MaxBytes)
            {
                throw new InvalidDataException($"The archive expands to more than {options.MaxBytes} bytes.");
            }

            await WriteFile(entry, path, ct).ConfigureAwait(false);
        }
        else if (entry.EntryType is TarEntryType.SymbolicLink && options.SymbolicLinks)
        {
            _links.Add(string.Join('/', segments), Crossed(entry, segments));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            CreateLink(entry, path);
        }
        else
        {
            throw new InvalidDataException($"Archive entry '{entry.Name}' is not a regular file or a directory.");
        }
    }

    private string[] EntryPath(TarEntry entry, bool isDirectory)
    {
        var name = isDirectory && entry.Name.Length != 0 && entry.Name[^1] == '/' ? entry.Name[..^1] : entry.Name;
        var segments = name.Split('/');
        var firstName = Array.FindIndex(segments, static segment => segment != ".");
        if (firstName < 0 && isDirectory)
        {
            return [];
        }

        if (firstName < 0 || !segments.Skip(firstName).All(IsPlainName) || (options.Root is { } top && !string.Equals(segments[firstName], top, StringComparison.Ordinal)))
        {
            throw new InvalidDataException($"Archive entry '{entry.Name}' has an unsafe path.");
        }

        var start = Math.Max(firstName, options.StripComponents);
        if (segments.Length <= start)
        {
            return [];
        }

        segments = segments[start..];
        if (Enumerable.Range(1, segments.Length - 1).Any(length => _links.ContainsKey(string.Join('/', segments[..length]))))
        {
            throw new InvalidDataException($"Archive entry '{entry.Name}' is below a link.");
        }

        return segments;
    }

    /// <summary>Checks symbolic-link targets against every link added to the tree.</summary>
    /// <exception cref="InvalidDataException">A symbolic-link target crosses another link.</exception>
    internal void ValidateLinks()
    {
        // A link is checked against every other link only now, because a later entry can turn a path it crosses into one.
        foreach (var (link, crossed) in _links)
        {
            if (crossed.Any(_links.ContainsKey))
            {
                throw new InvalidDataException($"Archive link '{link}' passes through another link.");
            }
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

    private static bool IsPlainName(string segment) =>
        segment.Length > 0
        && segment is not ("." or "..")
        && !segment.Any(static character => character is '\\' or ':' || char.IsControl(character));
}
